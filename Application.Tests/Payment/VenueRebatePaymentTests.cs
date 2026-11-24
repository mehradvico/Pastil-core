using Application.Common.Enumerable.Code;
using Application.Services.Order.PaymentSrv;
using Application.Services.Order.PaymentSrv.Dto;
using Application.Services.Order.RebateSrv;
using Application.Tests.Coach;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Entities.Entities.GroomerField;
using Entities.Entities.PansionField;
using Entities.Entities.PastilClubField;
using Entities.Entities.SchoolField;
using Microsoft.EntityFrameworkCore;
using Persistence.Context;
using Xunit;
using ClinicVenue = Entities.Entities.ClinicField.Clinic;
using GroomerVenue = Entities.Entities.GroomerField.Groomer;
using static Application.Tests.Coach.CoachReserveTestKit;

namespace Application.Tests.Payment;

public class VenueRebatePaymentTests(CoachLocalDbFixture fixture) : IClassFixture<CoachLocalDbFixture>
{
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

        using var context = fixture.NewContext();
        var input = new PaymentStartDto { UserId = 1 };
        if (venue == ClubRewardTargetTypeEnum.Clinic)
        {
            var clinic = new ClinicVenue { Name = "Clinic", Active = true, Approved = true };
            var service = new ClinicService { Clinic = clinic, AssistanceId = 42 };
            context.ClinicServices.Add(service);
            await context.SaveChangesAsync();
            var reserve = new ClinicReserve
            {
                Clinic = clinic, ClinicService = service, BookerId = 1, DoDate = Tomorrow(10),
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
                Groomer = groomer, GroomerService = service, BookerId = 1, DoDate = Tomorrow(10),
                OnlineAmount = 200_000, PaymentPrice = 150_000, RebatePrice = 50_000,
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
        AssertPayable(input, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(VenueRebateScopeEnum.Course)]
    public async Task SchoolCheckout_AcceptsSchoolAndCourseCodes(VenueRebateScopeEnum? scope)
    {
        if (!fixture.Available) return;

        using var context = fixture.NewContext();
        var course = new SchoolCourse { Name = "Course", Price = 200_000, School = new School { Name = "School" } };
        context.SchoolCourses.Add(course);
        await context.SaveChangesAsync();
        var reserve = new SchoolReserve
        {
            SchoolCourse = course, BookerId = 1, Price = 200_000, PaymentPrice = 150_000, RebatePrice = 50_000,
            Rebate = NewRebate(RebateTypeLabels.SchoolReserve, ClubRewardTargetTypeEnum.School, course.SchoolId,
                scope, scope.HasValue ? course.Id : null)
        };
        context.SchoolReserves.Add(reserve);
        await context.SaveChangesAsync();

        using var paymentContext = fixture.NewContext();
        var input = new PaymentStartDto { UserId = 1, SchoolReserveId = reserve.Id };
        var result = await NewPayments(paymentContext).InsertSchoolReservePaymentAsyncDto(input);
        AssertPayable(input, result);
    }

    [Theory]
    [InlineData(true, VenueRebateScopeEnum.Daycare)]
    [InlineData(false, VenueRebateScopeEnum.Boarding)]
    public async Task PansionCheckout_AcceptsACodeForTheReservedMode(bool daycare, VenueRebateScopeEnum scope)
    {
        if (!fixture.Available) return;

        using var context = fixture.NewContext();
        var pansion = new Pansion { Name = "Pansion", PansionPrice = 200_000, SchoolPrice = 200_000 };
        context.Pansions.Add(pansion);
        await context.SaveChangesAsync();
        var reserve = new PansionReserve
        {
            Pansion = pansion, BookerId = 1, Price = 200_000, PaymentPrice = 150_000, RebatePrice = 50_000,
            FromDate = daycare ? null : Tomorrow(10), ToDate = daycare ? null : Tomorrow(10).AddDays(1),
            SchoolCreateDate = daycare ? Tomorrow(10) : null,
            StartTime = daycare ? "10:00" : null, EndTime = daycare ? "11:00" : null,
            DayCount = daycare ? 0 : 1, HourCount = daycare ? 1 : 0,
            Rebate = NewRebate(RebateTypeLabels.PansionReserve, ClubRewardTargetTypeEnum.Pansion, pansion.Id, scope, null)
        };
        context.PansionReserves.Add(reserve);
        await context.SaveChangesAsync();

        using var paymentContext = fixture.NewContext();
        var input = new PaymentStartDto { UserId = 1, PansionReserveId = reserve.Id };
        var result = await NewPayments(paymentContext).InsertPansionReservePaymentAsyncDto(input);
        AssertPayable(input, result);
    }

    private PaymentService NewPayments(DataBaseContext context) =>
        new(context: context, mapper: fixture.Mapper, codeService: null!, walletService: null!, merchantService: null!,
            pansionReserve: null!, schoolReserve: null!, groomerReserve: null!, clinicReserve: null!, coachReserve: null!,
            productOrderService: null!, tripService: null!, cargoService: null!, pastilAiSubscriptionActivator: null!,
            consultationPurchaseActivator: null!, rebateService: new RebateService(context, fixture.Mapper),
            paymentTestModeService: null!, currentUserHelper: null!, httpContextAccessor: null!,
            configuration: null!, logger: null!, postCommit: null!);

    private static void AssertPayable(PaymentStartDto input, Application.Common.Dto.Result.BaseResultDto result)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(Resource.Notification.PleaseSelectTheMerchant, Assert.Single(result.Messages).Item1);
        Assert.Equal(50_000, input.RebateAmount);
        Assert.Equal(150_000, input.Amount);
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
