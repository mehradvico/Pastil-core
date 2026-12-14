using Application.Common.Helpers;
using Application.Services.ProductSrvs.MissingProductSrv;
using Application.Services.ProductSrvs.MissingProductSrv.Dto;
using Application.Tests.Clinic;
using Entities.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Application.Tests;

public class MissingProductIntakeTests(ClinicLocalDbFixture fixture) : IClassFixture<ClinicLocalDbFixture>
{
    [Fact]
    public async Task Veterinary_intake_submits_new_and_retried_drafts_without_an_image()
    {
        if (!fixture.Available) return;
        await using var db = fixture.NewContext();
        var storeType = new Code { Name = "Veterinary Store", Label = "StoreType_Test", Active = true };
        db.Codes.Add(storeType);
        await db.SaveChangesAsync();
        var store = new Store { Name = "Store", TypeId = storeType.Id, ReferralCode = Guid.NewGuid().ToString("N")[..8], Active = true };
        db.Stores.Add(store);
        await db.SaveChangesAsync();

        var now = DateTime.UtcNow;
        var legacy = new MissingProduct
        {
            StoreId = store.Id,
            Name = "Existing veterinary draft",
            NormalizedName = SearchNormalizeHelper.NormalizeNoSpace("Existing veterinary draft"),
            Source = "veterinary",
            Status = MissingProductStatus.Draft,
            Price = 125_000,
            CreateDate = now,
            UpdateDate = now
        };
        db.MissingProducts.Add(legacy);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var service = new MissingProductService(db, null, null, null, null, NullLogger<MissingProductService>.Instance);
        var request = new MissingProductBatchInputDto
        {
            Items =
            [
                new() { Name = "Vet item", Source = " VETERINARY ", Status = "submitted", Barcode = " ۰٠۱-A ", Price = 250_000, Quantity = 0 },
                new() { Name = legacy.Name, Source = "veterinary", Barcode = "0002", Quantity = 7 },
                new() { Name = "Clinic code", Source = "veterinary", Barcode = " ۹۰۰۰۱۲۳۴ " },
                new() { Name = "Shelf item", Source = "shelf", Status = "submitted" }
            ]
        };

        var result = await service.CreateBatchAsync(store.Id, request);
        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Data.Created);
        Assert.Equal(1, result.Data.AlreadyKnown);

        var queueFilter = new MissingProductAdminSearchDto { StoreId = store.Id, Status = "submitted" };
        var queue = await service.SearchAsync(queueFilter);
        Assert.True(queue.IsSuccess);
        Assert.Equal(3, queue.Data.Total);
        var created = Assert.Single(queue.Data.Items, x => x.Name == "Vet item");
        Assert.Equal("001-A", created.Barcode);
        Assert.Equal(250_000L, created.Price);
        Assert.Equal(0, created.Quantity);
        Assert.Null(created.PictureUrl);
        Assert.NotNull(created.SubmittedAtUtc);
        Assert.Null(Assert.Single(queue.Data.Items, x => x.Name == "Clinic code").Barcode);

        var resumed = Assert.Single(queue.Data.Items, x => x.Id == legacy.Id);
        Assert.Equal("0002", resumed.Barcode);
        Assert.Equal(125_000L, resumed.Price);
        Assert.Equal(7, resumed.Quantity);
        Assert.NotNull(resumed.SubmittedAtUtc);

        var sellerList = await service.ListAsync(store.Id, 20);
        var shelf = Assert.Single(sellerList.Data.Items, x => x.Name == "Shelf item");
        Assert.Equal("draft", shelf.Status);
        Assert.False((await service.SubmitAsync(store.Id, shelf.Id)).IsSuccess);

        request.Items[1].Barcode = "another-code";
        var replay = await service.CreateBatchAsync(store.Id, request);
        Assert.Equal(0, replay.Data.Created);
        Assert.Equal(4, replay.Data.AlreadyKnown);
        var replayedQueue = await service.SearchAsync(queueFilter);
        Assert.Equal("0002", Assert.Single(replayedQueue.Data.Items, x => x.Id == legacy.Id).Barcode);
    }
}
