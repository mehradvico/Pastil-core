using Api.Areas.Provider.Controllers;
using Application.Services.ProductSrvs.AiProductMatchSrv;
using Application.Common.Interface;
using Application.Services.Dto;
using Application.Services.ProductSrvs.AiProductMatchSrv.Iface;
using Application.Services.ReserveCompleteSrv;
using Entities.Entities.ClinicField;
using Entities.Entities;
using Entities.Entities.CoachField;
using Entities.Entities.GroomerField;
using Entities.Entities.PansionField;
using Entities.Entities.SchoolField;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Xunit;
using static Application.Tests.Clinic.ClinicReserveTestKit;

namespace Application.Tests.Clinic;

public class ReserveInvoiceAnalyzeTests(ClinicLocalDbFixture fixture) : IClassFixture<ClinicLocalDbFixture>
{
    private sealed class Owner(long id) : ICurrentUserHelper
    {
        public CurrentUserDto CurrentUser { get; } = new() { UserId = id };
    }

    // Only the external OCR provider is simulated. The actions, catalog, serializer and storage are real.
    private sealed class InvoiceReader(string response) : IAiProductMatchGeminiClient
    {
        public bool IsAvailable(out string name) { name = "test"; return true; }
        public Task<AiProductMatchGeminiCallResult> GenerateJsonAsync(string system, string prompt,
            IReadOnlyList<(string MimeType, byte[] Bytes)> images, CancellationToken ct) =>
            Task.FromResult(AiProductMatchGeminiCallResult.Success(response));
    }

    private static JsonElement Data(IActionResult result) => JsonSerializer.SerializeToElement(
        Assert.IsType<OkObjectResult>(result).Value, ReserveInvoiceFinancialRules.JsonOptions).GetProperty("data");

    [Fact]
    public async Task Catalog_quotes_the_reserved_mode_pet_size_and_venue_for_each_kind()
    {
        Assert.True(fixture.Available, "LocalDB required");
        using var db = fixture.NewContext();
        var pet = new UserPet { Name = "Pet", Size = "S" };
        var assistance = new Assistance { Name = "Service", Active = true };
        var salon = new Entities.Entities.GroomerField.Groomer { Name = "Salon", ServiceInSalon = true };
        var service = new GroomerService { Groomer = salon, Assistance = assistance, Active = true, Approved = true };
        var groomerReserve = new GroomerReserve { Groomer = salon, UserPet = pet };
        db.GroomerServicePackages.AddRange(
            new GroomerServicePackage { GroomerService = service, Name = "Cut", Active = true, PetSize = "Small,Medium", Price = 350000 },
            new GroomerServicePackage { GroomerService = service, Name = "Cut", Active = true, PetSize = "XS", Price = 450000 },
            new GroomerServicePackage { GroomerService = service, Name = "Cut", Active = true, PetSize = "S,Huge", Price = 400000 },
            new GroomerServicePackage { GroomerService = service, Name = "Cut", Active = true, PetSize = "Large", Price = 500000 });
        db.GroomerReserves.Add(groomerReserve);
        var coachReserve = new CoachReserve { CoachId = 21, UserPet = pet, Mode = (int)CoachServiceModeEnum.InPerson, StayDays = 2 };
        var training = new CoachService { CoachId = 21, Assistance = assistance, Active = true, Approved = true };
        db.CoachServicePackages.Add(new() { CoachService = training, Name = "Training", Active = true, Price = 100,
            Types = [new() { Mode = coachReserve.Mode, StayDays = 2, Price = 800000, DailyPrice = 150000 }] });
        db.CoachReserves.Add(coachReserve);
        var stay = new PansionReserve { PansionId = 22 };
        var school = new SchoolReserve { SchoolCourse = new SchoolCourse { SchoolId = 22, Name = "Course" } };
        db.PansionReserves.Add(stay);
        db.SchoolReserves.Add(school);
        db.ReserveExtraPackages.AddRange(
            new ReserveExtraPackage { Kind = "school", VenueId = 22, Name = "Extra", Price = 50000 },
            new ReserveExtraPackage { Kind = "pansion", VenueId = 22, Name = "Extra", Price = 65000 },
            new ReserveExtraPackage { Kind = "pansion", VenueId = 23, Name = "Extra", Price = 99000 });
        await db.SaveChangesAsync();

        foreach (var (kind, id, price) in new[] { ("groomer", groomerReserve.Id, 350000m), ("coach", coachReserve.Id, 1100000m),
            ("pansion", stay.Id, 65000m), ("school", school.Id, 50000m) })
        {
            var package = Assert.Single(await ReserveInvoiceCatalog.LoadAsync(db, kind, id, default));
            Assert.Equal(price, package.CatalogUnitPrice);
        }
    }

    [Fact]
    public async Task Analysis_matches_printed_names_and_confirmation_keeps_invoice_prices_independent_of_catalog()
    {
        Assert.True(fixture.Available, "LocalDB required");
        var world = await BuildWorldAsync(fixture);
        var booked = await NewReserveService(fixture).CreateAsync(Input(world, Tomorrow(10)), world.BookerId);
        Assert.True(booked.IsSuccess);
        var id = booked.Data.Id;
        using var db = fixture.NewContext();
        await db.ClinicReserves.Where(r => r.Id == id).ExecuteUpdateAsync(u => u
            .SetProperty(r => r.IsReserved, true).SetProperty(r => r.DoDate, DateTime.Now.AddHours(-1)));
        ClinicServicePackage Package(string name, double price) =>
            new() { ClinicServiceId = world.ServiceId, Name = name, Active = true, Price = price };
        var visit = Package("ویزیت کلی", 1056000);
        var cbc = Package("آزمایش CBC", 100);
        cbc.Types = [new() { Mode = (int)ClinicServiceModeEnum.InPerson, Price = 770000 }];
        var skin = Package("سیتولوژی پوست", 1760000);
        var ear = Package("سیتولوژی گوش", 1100000);
        var sameName = Package("سیتولوژی گوش", 1200000);
        var incompatible = Package("آزمایش CBC", 5000);
        incompatible.PetSize = "Large";
        db.ClinicServicePackages.AddRange(visit, cbc, skin, ear, sameName, incompatible);
        await db.SaveChangesAsync();
        var ocr = $$"""
            {"finalAmount":"۶۲٬۳۰۴٬۰۰۰","items":[
              {"name":"ویزیت","quantity":1,"netAmount":9600000},
              {"name":"(پ) CBC"},
              {"name":"سیتولوژی تماسی پوست (پ)","quantity":2,"unitPrice":8000000},
              {"name":"سیتولوژی گوش (پ)","totalAmount":0,"matchedPackageId":{{ear.Id}}},
              {"name":"ردیف ناخوانا","netAmount":1230,"matchedPackageId":99999999}]}
            """;
        var owner = new Owner(world.Seed.OwnerUserId);
        var analyzer = new ReserveInvoiceAnalyzeController(new ReserveInvoiceAnalysisService(db, new InvoiceReader(ocr), new AiProductMatchExecutionGate()), owner);
        var file = new FormFile(new MemoryStream([0xff, 0xd8, 0xff]), 0, 3, "file", "receipt.jpg");
        var draft = Data(await analyzer.Analyze("clinic", id, default, file: file, currency: "IRR"));
        var rows = draft.GetProperty("items");
        Assert.Equal(visit.Id, rows[0].GetProperty("matchedPackageId").GetInt64());
        Assert.Equal(960000m, rows[0].GetProperty("suggestion").GetProperty("displayAmount").GetDecimal());
        Assert.Equal("netAmount", rows[0].GetProperty("suggestion").GetProperty("amountSource").GetString());
        Assert.Equal(cbc.Id, rows[1].GetProperty("packageId").GetInt64());
        Assert.Equal(770000m, rows[1].GetProperty("suggestion").GetProperty("displayAmount").GetDecimal());
        Assert.Equal("catalogUnitPrice", rows[1].GetProperty("suggestion").GetProperty("amountSource").GetString());
        Assert.Equal(JsonValueKind.Null, rows[1].GetProperty("unitPrice").ValueKind);
        Assert.Equal(skin.Id, rows[2].GetProperty("matchedPackageId").GetInt64());
        Assert.Equal("unitPrice", rows[2].GetProperty("suggestion").GetProperty("amountSource").GetString());
        Assert.Equal(800000m, rows[2].GetProperty("suggestion").GetProperty("displayAmount").GetDecimal());
        Assert.Equal(JsonValueKind.Null, rows[3].GetProperty("matchedPackageId").ValueKind);
        Assert.Equal(0m, rows[3].GetProperty("suggestion").GetProperty("displayAmount").GetDecimal());
        Assert.Equal(new[] { ear.Id, sameName.Id }.Order(), rows[3].GetProperty("suggestion")
            .GetProperty("candidates").EnumerateArray().Select(p => p.GetProperty("id").GetInt64()).Order());
        Assert.Equal(JsonValueKind.Null, rows[4].GetProperty("matchedPackageId").ValueKind);
        Assert.Equal(6230400m, draft.GetProperty("finalAmount").GetDecimal());
        Assert.False(await db.ReserveInvoices.AnyAsync(i => i.ReserveId == id));

        var invoices = new ReserveInvoiceController(new ReserveInvoiceService(db), owner);
        var uploaded = Data(await invoices.Upload("clinic", id, default, file: file));
        Assert.Equal(uploaded.GetProperty("contentSha256").GetString(), draft.GetProperty("contentSha256").GetString());
        var storedId = uploaded.GetProperty("id").GetInt64();
        var hash = uploaded.GetProperty("contentSha256").GetString();
        var fromStoredFile = Data(await analyzer.Analyze("clinic", id, default, currency: "IRR", invoiceId: storedId, contentSha256: hash));
        Assert.Equal(draft.GetRawText(), fromStoredFile.GetRawText());
        Assert.IsType<ConflictObjectResult>(await analyzer.Analyze("clinic", id, default, invoiceId: storedId, contentSha256: new string('0', 64)));
        Assert.IsType<BadRequestObjectResult>(await analyzer.Analyze("clinic", id, default, file: file, invoiceId: storedId, contentSha256: hash));
        var confirmed = Data(await invoices.ConfirmFinancials("clinic", id, new()
        {
            Confirmed = true, InvoiceId = uploaded.GetProperty("id").GetInt64(),
            ContentSha256 = uploaded.GetProperty("contentSha256").GetString(),
            Financials = draft.Deserialize<ReserveInvoiceFinancialDraft>(ReserveInvoiceFinancialRules.JsonOptions)
        }, default));
        Assert.Equal(6230400m, confirmed.GetProperty("finalAmount").GetDecimal());
        Assert.Equal(960000m, confirmed.GetProperty("items")[0].GetProperty("netAmount").GetDecimal());
        Assert.Equal(JsonValueKind.Null, confirmed.GetProperty("items")[1].GetProperty("unitPrice").ValueKind);
        Assert.False(confirmed.GetProperty("items")[1].TryGetProperty("suggestion", out _));
        Assert.Null(await db.ClinicReserves.Where(r => r.Id == id).Select(r => r.FinalAmount).SingleAsync());
    }
}
