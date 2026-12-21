using Application.Common.Enumerable.Code;
using Application.Services.Order.PaymentSrv;
using Application.Services.Order.PaymentGatewaySrv.Iface;
using Application.Services.Setting.CodeSrv.Iface;
using Application.Services.Order.PaymentSrv.Dto;
using Application.Services.Order.RebateSrv;
using Application.Services.Order.RebateSrv.Dto;
using Application.Tests.Coach;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Entities.Entities.CoachField;
using Entities.Entities.GroomerField;
using Entities.Entities.PansionField;
using Entities.Entities.PastilClubField;
using Entities.Entities.SchoolField;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Persistence.Context;
using Xunit;
using ClinicVenue = Entities.Entities.ClinicField.Clinic;
using GroomerVenue = Entities.Entities.GroomerField.Groomer;
using static Application.Tests.Coach.CoachReserveTestKit;

namespace Application.Tests.Payment;

public class VenueRebatePaymentTests(CoachLocalDbFixture fixture) : IClassFixture<CoachLocalDbFixture>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SecondServiceDiscount_ChangesOnlyThatServiceAndPreservesItsFunding(bool automatic)
    {
        if (!fixture.Available) return;

        var world = await BuildWorldAsync(fixture);
        using var context = fixture.NewContext();
        var assistance = new Assistance { Name = "Second service", Active = true };
        var second = new CoachService
        {
            CoachId = world.CoachId, Assistance = assistance, Active = true, Approved = true,
            DurationMinutes = 30, CommissionPercent = 20
        };
        var package = new CoachServicePackage
        {
            CoachService = second, Name = "Second package", Price = 700_000, PrePaymentPrice = 400_000, Active = true
        };
        context.CoachServicePackages.Add(package);
        await context.SaveChangesAsync();

        var rebate = NewRebate(RebateTypeLabels.CoachReserve, ClubRewardTargetTypeEnum.Coach, world.CoachId,
            VenueRebateScopeEnum.Service, second.Id);
        rebate.IsAutomatic = automatic;
        rebate.SiteFundedPercent = 25;
        rebate.ProviderFundedPercent = 75;
        if (automatic)
        {
            var smaller = NewRebate(RebateTypeLabels.CoachReserve, ClubRewardTargetTypeEnum.Coach, world.CoachId,
                VenueRebateScopeEnum.Service, world.ServiceId);
            smaller.IsAutomatic = true;
            smaller.Type = rebate.Type;
            var cannotFund = NewRebate(RebateTypeLabels.CoachReserve, ClubRewardTargetTypeEnum.Coach, world.CoachId,
                VenueRebateScopeEnum.Service, second.Id);
            cannotFund.IsAutomatic = true;
            cannotFund.Type = rebate.Type;
            cannotFund.PriceValue = 99;
            context.Rebate.AddRange(smaller, cannotFund);
        }
        context.Rebate.Add(rebate);
        await context.SaveChangesAsync();

        var rebates = new RebateService(context, fixture.Mapper);
        var reservations = NewReserveService(fixture, rebate: rebates);
        var input = Input(world, Tomorrow(10));
        input.ExtraPackageIds.Add(package.Id);
        var created = await reservations.CreateAsync(input, world.BookerId);
        Assert.True(created.IsSuccess);
        Assert.Equal(automatic, created.Data.IsAutomaticDiscount);
        Assert.Equal(600_000, created.Data.OnlineAmount);
        Assert.Equal(automatic ? 100_000 : 0, created.Data.RebatePrice);
        Assert.Equal(automatic ? 500_000 : 600_000, created.Data.PaymentPrice);

        var applied = await reservations.SetRebateCodeAsync(created.Data.Id, rebate.CodeValue, world.BookerId);
        Assert.Equal(!automatic, applied.IsSuccess);
        using var paymentContext = fixture.NewContext();
        var payment = new PaymentStartDto { UserId = world.BookerId, CoachReserveId = created.Data.Id };
        var checkout = await NewPayments(paymentContext).InsertCoachReservePaymentAsyncDto(payment);
        Assert.Equal(Resource.Notification.PleaseSelectTheMerchant, Assert.Single(checkout.Messages).Item1);
        Assert.Equal(600_000, payment.GrossAmount);
        Assert.Equal(100_000, payment.RebateAmount);
        Assert.Equal(500_000, payment.Amount);

        var paid = await PayAsync(fixture, created.Data.Id);
        Assert.Equal(425_000, paid.ProviderShare);
        Assert.Equal(75_000, paid.SiteShare);
        using var verify = fixture.NewContext();
        var items = await verify.CoachReserveItems.AsNoTracking().Where(item => item.CoachReserveId == paid.Id).ToListAsync();
        var primary = Assert.Single(items, item => item.CoachServiceId == world.ServiceId);
        var discounted = Assert.Single(items, item => item.CoachServiceId == second.Id);
        Assert.Equal(180_000, primary.ProviderShare);
        Assert.Equal(20_000, primary.SiteShare);
        Assert.Equal(245_000, discounted.ProviderShare);
        Assert.Equal(55_000, discounted.SiteShare);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PackageDiscount_OnlyChangesTheSelectedPackageOfTheSameService(bool automatic)
    {
        if (!fixture.Available) return;

        var world = await BuildWorldAsync(fixture);
        using var context = fixture.NewContext();
        var package = new CoachServicePackage
        {
            CoachServiceId = world.ServiceId, Name = "Target package",
            Price = 700_000, PrePaymentPrice = 400_000, Active = true
        };
        context.CoachServicePackages.Add(package);
        await context.SaveChangesAsync();

        var rebate = NewRebate(RebateTypeLabels.CoachReserve, ClubRewardTargetTypeEnum.Coach, world.CoachId,
            VenueRebateScopeEnum.Package, package.Id);
        var rebateType = await context.Codes.FirstOrDefaultAsync(row => row.Label == RebateTypeLabels.CoachReserve);
        if (rebateType != null) rebate.Type = rebateType;
        rebate.IsAutomatic = automatic;
        rebate.SiteFundedPercent = 25m;
        rebate.ProviderFundedPercent = 75m;
        context.Rebate.Add(rebate);
        await context.SaveChangesAsync();

        var reservations = NewReserveService(fixture, rebate: new RebateService(context, fixture.Mapper));
        var sibling = await reservations.CreateAsync(Input(world, Tomorrow(10)), world.BookerId);
        Assert.True(sibling.IsSuccess);
        Assert.Equal(0, sibling.Data.RebatePrice);
        Assert.False((await reservations.SetRebateCodeAsync(sibling.Data.Id, rebate.CodeValue, world.BookerId)).IsSuccess);

        var input = Input(world, Tomorrow(13));
        input.ExtraPackageIds.Add(package.Id);
        var created = await reservations.CreateAsync(input, world.BookerId);
        Assert.True(created.IsSuccess);
        Assert.Equal(automatic, created.Data.IsAutomaticDiscount);
        Assert.Equal(automatic ? 100_000 : 0, created.Data.RebatePrice);
        if (!automatic)
            Assert.True((await reservations.SetRebateCodeAsync(created.Data.Id, rebate.CodeValue, world.BookerId)).IsSuccess);

        using var paymentContext = fixture.NewContext();
        var payment = new PaymentStartDto { UserId = world.BookerId, CoachReserveId = created.Data.Id };
        var checkout = await NewPayments(paymentContext).InsertCoachReservePaymentAsyncDto(payment);
        Assert.Equal(Resource.Notification.PleaseSelectTheMerchant, Assert.Single(checkout.Messages).Item1);
        Assert.Equal(600_000, payment.GrossAmount);
        Assert.Equal(100_000, payment.RebateAmount);
        Assert.Equal(500_000, payment.Amount);

        var paid = await PayAsync(fixture, created.Data.Id);
        Assert.Equal(465_000, paid.ProviderShare);
        Assert.Equal(35_000, paid.SiteShare);
        using var verify = fixture.NewContext();
        var items = await verify.CoachReserveItems.AsNoTracking().Where(item => item.CoachReserveId == paid.Id).ToListAsync();
        var fullPrice = Assert.Single(items, item => item.CoachServicePackageId == world.PackageId);
        var discounted = Assert.Single(items, item => item.CoachServicePackageId == package.Id);
        Assert.Equal(180_000, fullPrice.ProviderShare);
        Assert.Equal(20_000, fullPrice.SiteShare);
        Assert.Equal(285_000, discounted.ProviderShare);
        Assert.Equal(15_000, discounted.SiteShare);
    }

    [Fact]
    public async Task PackageScopeOptionsAndCreation_UsePackagesFromTheSelectedCenter()
    {
        if (!fixture.Available) return;

        var world = await BuildWorldAsync(fixture);
        var other = await BuildWorldAsync(fixture);
        using var context = fixture.NewContext();
        var deleted = new CoachServicePackage { CoachServiceId = world.ServiceId, Name = "Deleted", Deleted = true };
        context.CoachServicePackages.Add(deleted);
        if (!await context.Codes.AnyAsync(row => row.Label == RebateTypeLabels.CoachReserve))
            context.Codes.Add(new Code { Name = "Coach reserve", Label = RebateTypeLabels.CoachReserve });
        await context.SaveChangesAsync();

        var rebates = new RebateService(context, fixture.Mapper);
        var options = await rebates.GetScopeOptionsAsync(ClubRewardTargetTypeEnum.Coach, world.CoachId);
        var package = Assert.Single(options.Data, row => row.ScopeType == VenueRebateScopeEnum.Package);
        Assert.Equal(world.PackageId, package.ScopeId);
        Assert.False(string.IsNullOrWhiteSpace(package.ServiceName));

        RebateDto Promotion(long scopeId) => new()
        {
            Name = "Package promotion", IsAutomatic = true, Active = true, ScopeType = VenueRebateScopeEnum.Package,
            ScopeId = scopeId, PriceValue = 10, StartDatetime = DateTime.Today, EndDatetime = DateTime.Today
        };
        Assert.False((await rebates.InsertForTargetAsync(Promotion(other.PackageId), ClubRewardTargetTypeEnum.Coach, world.CoachId)).IsSuccess);
        Assert.False((await rebates.InsertForTargetAsync(Promotion(deleted.Id), ClubRewardTargetTypeEnum.Coach, world.CoachId)).IsSuccess);
        Assert.True((await rebates.InsertForTargetAsync(Promotion(world.PackageId), ClubRewardTargetTypeEnum.Coach, world.CoachId)).IsSuccess);
    }

    [Fact]
    public async Task AutomaticDiscount_RequiresAnOwnedNonDeletedService()
    {
        if (!fixture.Available) return;

        var world = await BuildWorldAsync(fixture);
        using var context = fixture.NewContext();
        var other = new CoachService { CoachId = world.CoachId + 1_000_000, AssistanceId = world.AssistanceId };
        var deleted = new CoachService { CoachId = world.CoachId, AssistanceId = world.AssistanceId + 1_000_000, Deleted = true };
        context.CoachServices.AddRange(other, deleted);
        var type = await context.Codes.FirstOrDefaultAsync(row => row.Label == RebateTypeLabels.CoachReserve)
            ?? new Code { Name = "Coach reserve", Label = RebateTypeLabels.CoachReserve };
        if (type.Id == 0) context.Codes.Add(type);
        await context.SaveChangesAsync();

        RebateDto InputFor(long? id) => new()
        {
            Name = "Automatic", ScopeType = VenueRebateScopeEnum.Service, ScopeId = id,
            IsAutomatic = true, Active = true, PriceValue = 10, StartDatetime = DateTime.Today, EndDatetime = DateTime.Today
        };
        var rebates = new RebateService(context, fixture.Mapper);
        foreach (var invalid in new long?[] { null, other.Id, deleted.Id })
            Assert.False((await rebates.InsertForTargetAsync(InputFor(invalid), ClubRewardTargetTypeEnum.Coach, world.CoachId)).IsSuccess);

        var result = await rebates.InsertForTargetAsync(InputFor(world.ServiceId), ClubRewardTargetTypeEnum.Coach, world.CoachId);
        Assert.True(result.IsSuccess);
        var stored = await context.Rebate.AsNoTracking().SingleAsync(row => row.Id == result.Data.Id);
        Assert.True(stored.IsAutomatic);
        Assert.Equal(world.ServiceId, stored.ScopeId);
        Assert.Equal(0m, stored.SiteFundedPercent);
        Assert.Equal(100m, stored.ProviderFundedPercent);
    }

    [Fact]
    public async Task Expiration_disables_automatic_discounts_after_their_last_day()
    {
        if (!fixture.Available) return;

        var world = await BuildWorldAsync(fixture);
        using var context = fixture.NewContext();
        var today = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Iran Standard Time").Date;
        Rebate Promotion(DateTime endDate, bool automatic)
        {
            var rebate = NewRebate(RebateTypeLabels.CoachReserve, ClubRewardTargetTypeEnum.Coach, world.CoachId,
                VenueRebateScopeEnum.Service, world.ServiceId);
            rebate.IsAutomatic = automatic;
            rebate.StartDatetime = today.AddDays(-2);
            rebate.EndDatetime = endDate;
            return rebate;
        }

        var ended = Promotion(today.AddDays(-1), automatic: true);
        var endsToday = Promotion(today, automatic: true);
        var code = Promotion(today.AddDays(-1), automatic: false);
        context.Rebate.AddRange(ended, endsToday, code);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        var rebates = new RebateService(context, fixture.Mapper);

        await rebates.DeactivateExpiredAutomaticAsync();

        var flags = await context.Rebate.Where(row => row.TargetId == world.CoachId)
            .ToDictionaryAsync(row => row.Id, row => row.Active);
        Assert.False(flags[ended.Id]);
        Assert.True(flags[endsToday.Id]);
        Assert.True(flags[code.Id]);
        Assert.False((await rebates.SetActiveAsync(ended.Id, active: true)).IsSuccess);
    }

    [Theory]
    [InlineData(VenueRebateScopeEnum.Service, true)]
    [InlineData(VenueRebateScopeEnum.Specialty, true)]
    [InlineData(VenueRebateScopeEnum.Service, false)]
    public async Task CoachCheckout_RevalidatesTheAppliedCodeAgainstTheReservation(
        VenueRebateScopeEnum scope, bool scopeStillMatches)
    {
        if (!fixture.Available) return;

        var world = await BuildWorldAsync(fixture);
        using var context = fixture.NewContext();
        var scopeId = scope == VenueRebateScopeEnum.Service ? world.ServiceId : world.AssistanceId;
        var rebate = NewRebate(RebateTypeLabels.CoachReserve, ClubRewardTargetTypeEnum.Coach, world.CoachId, scope, scopeId);
        context.Rebate.Add(rebate);
        await context.SaveChangesAsync();

        var rebates = new RebateService(context, fixture.Mapper);
        var reservations = NewReserveService(fixture, rebate: rebates);
        var created = await reservations.CreateAsync(Input(world, Tomorrow(10)), world.BookerId);
        Assert.True(created.IsSuccess);
        Assert.True((await reservations.SetRebateCodeAsync(created.Data.Id, rebate.CodeValue, world.BookerId)).IsSuccess);

        if (!scopeStillMatches)
        {
            await context.Rebate.Where(row => row.Id == rebate.Id)
                .ExecuteUpdateAsync(update => update.SetProperty(row => row.ScopeId, world.ServiceId + 1));
        }

        using var paymentContext = fixture.NewContext();
        var payments = NewPayments(paymentContext);
        var input = new PaymentStartDto { CoachReserveId = created.Data.Id, UserId = world.BookerId };

        var result = await payments.InsertCoachReservePaymentAsyncDto(input);

        Assert.False(result.IsSuccess);
        // The merchant guard is reached only after rebate validation and before payment persistence.
        Assert.Equal(scopeStillMatches
            ? Resource.Notification.PleaseSelectTheMerchant
            : Resource.Notification.NotPossibleUseRebateCode, Assert.Single(result.Messages).Item1);
        if (scopeStillMatches)
        {
            Assert.Equal(50_000, input.RebateAmount);
            Assert.Equal(150_000, input.Amount);
        }
        Assert.False(await paymentContext.Payments.AnyAsync());
    }

    [Theory]
    [InlineData(ClubRewardTargetTypeEnum.Clinic)]
    [InlineData(ClubRewardTargetTypeEnum.Groomer)]
    public async Task ClinicAndGroomerCheckout_AcceptAnAppliedSpecialtyCode(ClubRewardTargetTypeEnum venue)
    {
        if (!fixture.Available) return;

        var userId = fixture.Seed().LikerUserId;
        using var context = fixture.NewContext();
        var input = new PaymentStartDto { UserId = userId };
        if (venue == ClubRewardTargetTypeEnum.Clinic)
        {
            var clinic = new ClinicVenue { Name = "Clinic", Active = true, Approved = true };
            var service = new ClinicService { Clinic = clinic, AssistanceId = 42 };
            context.ClinicServices.Add(service);
            await context.SaveChangesAsync();
            var reserve = new ClinicReserve
            {
                Clinic = clinic, ClinicService = service, BookerId = userId, DoDate = Tomorrow(10),
                OnlineAmount = 200_000, PaymentPrice = 150_000, RebatePrice = 50_000,
                Rebate = NewRebate(RebateTypeLabels.ClinicReserve, venue, clinic.Id, VenueRebateScopeEnum.Specialty, 42)
            };
            context.ClinicReserves.Add(reserve);
            await context.SaveChangesAsync();
            input.ClinicReserveId = reserve.Id;
        }
        else
        {
            var groomer = new GroomerVenue { Name = "Groomer", Active = true, Approved = true };
            var service = new GroomerService { Groomer = groomer, AssistanceId = 42 };
            context.GroomerServices.Add(service);
            await context.SaveChangesAsync();
            var reserve = new GroomerReserve
            {
                Groomer = groomer, GroomerService = service, BookerId = userId, DoDate = Tomorrow(10),
                OnlineAmount = 300_000, PickupFee = 100_000, PaymentPrice = 250_000, RebatePrice = 50_000,
                Rebate = NewRebate(RebateTypeLabels.GroomerReserve, venue, groomer.Id, VenueRebateScopeEnum.Specialty, 42)
            };
            context.GroomerReserves.Add(reserve);
            await context.SaveChangesAsync();
            input.GroomerReserveId = reserve.Id;
        }

        using var paymentContext = fixture.NewContext();
        var payments = NewPayments(paymentContext);
        var result = input.ClinicReserveId.HasValue
            ? await payments.InsertClinicReservePaymentAsyncDto(input)
            : await payments.InsertGroomerReservePaymentAsyncDto(input);
        AssertPayable(input, result, venue == ClubRewardTargetTypeEnum.Groomer ? 250_000 : 150_000);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(VenueRebateScopeEnum.Course)]
    public async Task SchoolCheckout_AcceptsSchoolAndCourseCodes(VenueRebateScopeEnum? scope)
    {
        if (!fixture.Available) return;

        var userId = fixture.Seed().LikerUserId;
        using var context = fixture.NewContext();
        var course = new SchoolCourse { Name = "Course", Price = 200_000, School = new School { Name = "School" } };
        context.SchoolCourses.Add(course);
        await context.SaveChangesAsync();
        var reserve = new SchoolReserve
        {
            SchoolCourse = course, BookerId = userId, Price = 200_000, PaymentPrice = 150_000, RebatePrice = 50_000,
            Rebate = NewRebate(RebateTypeLabels.SchoolReserve, ClubRewardTargetTypeEnum.School, course.SchoolId,
                scope, scope.HasValue ? course.Id : null)
        };
        context.SchoolReserves.Add(reserve);
        await context.SaveChangesAsync();

        using var paymentContext = fixture.NewContext();
        var input = new PaymentStartDto { UserId = userId, SchoolReserveId = reserve.Id };
        var result = await NewPayments(paymentContext).InsertSchoolReservePaymentAsyncDto(input);
        AssertPayable(input, result);
    }

    [Theory]
    [InlineData(true, VenueRebateScopeEnum.Daycare)]
    [InlineData(false, VenueRebateScopeEnum.Boarding)]
    public async Task PansionCheckout_AcceptsACodeForTheReservedMode(bool daycare, VenueRebateScopeEnum scope)
    {
        if (!fixture.Available) return;

        var userId = fixture.Seed().LikerUserId;
        using var context = fixture.NewContext();
        var pansion = new Pansion { Name = "Pansion", PansionPrice = 200_000, SchoolPrice = 200_000 };
        context.Pansions.Add(pansion);
        await context.SaveChangesAsync();
        var reserve = new PansionReserve
        {
            Pansion = pansion, BookerId = userId, Price = 200_000, PaymentPrice = 150_000, RebatePrice = 50_000,
            FromDate = daycare ? null : Tomorrow(10), ToDate = daycare ? null : Tomorrow(10).AddDays(1),
            SchoolCreateDate = daycare ? Tomorrow(10) : null,
            StartTime = daycare ? "10:00" : null, EndTime = daycare ? "11:00" : null,
            DayCount = daycare ? 0 : 1, HourCount = daycare ? 1 : 0,
            Rebate = NewRebate(RebateTypeLabels.PansionReserve, ClubRewardTargetTypeEnum.Pansion, pansion.Id, scope, null)
        };
        context.PansionReserves.Add(reserve);
        await context.SaveChangesAsync();

        using var paymentContext = fixture.NewContext();
        var input = new PaymentStartDto { UserId = userId, PansionReserveId = reserve.Id };
        var result = await NewPayments(paymentContext).InsertPansionReservePaymentAsyncDto(input);
        AssertPayable(input, result);
    }

    private PaymentService NewPayments(DataBaseContext context) =>
        new(context: context, mapper: fixture.Mapper,
            codeService: FakeProxy<ICodeService>.Create((method, _) => method.Name == nameof(ICodeService.GetIdByLabelAsync)
                ? Task.FromResult(1L) : null).Instance,
            walletService: null!, merchantService: null!,
            pansionReserve: null!, schoolReserve: null!, groomerReserve: null!, clinicReserve: null!, coachReserve: null!,
            productOrderService: null!, tripService: null!, cargoService: null!, pastilAiSubscriptionActivator: null!,
            consultationPurchaseActivator: null!, rebateService: new RebateService(context, fixture.Mapper),
            paymentTestModeService: FakeProxy<IPaymentTestModeService>.Create().Instance,
            currentUserHelper: null!, httpContextAccessor: new HttpContextAccessor(),
            configuration: null!, logger: NullLogger<PaymentService>.Instance, postCommit: null!);

    private static void AssertPayable(PaymentStartDto input, Application.Common.Dto.Result.BaseResultDto result,
        double expectedAmount = 150_000)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(Resource.Notification.PleaseSelectTheMerchant, Assert.Single(result.Messages).Item1);
        Assert.Equal(50_000, input.RebateAmount);
        Assert.Equal(expectedAmount, input.Amount);
    }

    private static Rebate NewRebate(string label, ClubRewardTargetTypeEnum target, long targetId,
        VenueRebateScopeEnum? scope, long? scopeId) =>
        new()
        {
            Name = "Venue checkout",
            CodeValue = Guid.NewGuid().ToString("N"),
            Type = new Code { Name = label, Label = label },
            TargetType = target,
            TargetId = targetId,
            ScopeType = scope,
            ScopeId = scopeId,
            SiteFundedPercent = 0,
            ProviderFundedPercent = 100,
            StartDatetime = DateTime.Today,
            EndDatetime = DateTime.Today.AddDays(1),
            Active = true,
            UseCount = 1,
            MaxUsePerUser = 1,
            PriceValue = 25
        };
}
