using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Services.Dto;
using Application.Services.Order.PaymentSrv;
using Application.Services.PansionSrvs.PansionReserveSrv;
using Application.Services.PansionSrvs.PansionReserveSrv.Dto;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Application.Services.ReserveCompleteSrv;
using Application.Services.TripSrv.TripSrv.Iface;
using Application.Services.FinanceSrvs.SettlementSrv;
using Entities.Entities;
using Entities.Entities.PansionField;
using Entities.Entities.SchoolField;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Application.Tests.Coach;

public class StaySchoolCompletionTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _fixture;
    public StaySchoolCompletionTests(CoachLocalDbFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task UnpaidPansionDetailAndCancellation_PreserveQuoteWithoutRefundOrLatePayment()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var db = _fixture.NewContext();
        var venue = new Pansion { Name = "Unpaid stay", ProviderId = seed.ProviderId, CityId = seed.CityId,
            StateId = seed.StateId, Active = true, Approve = true };
        var stay = new PansionReserve
        {
            Pansion = venue, BookerId = seed.OtherUserId,
            UserPet = new UserPet { UserId = seed.OtherUserId, PetId = seed.PetId, Name = "stay pet" },
            Status = new Code { Name = "Registered", Label = "PansionReserveState_Registered", Active = true },
            Price = 3000000, PaymentPrice = 3000000, FromDate = DateTime.Today.AddDays(1), ToDate = DateTime.Today.AddDays(3)
        };
        db.PansionReserves.Add(stay);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var admin = new CurrentUserDto { UserId = seed.OwnerUserId, RoleId = (long)RoleEnum.Admin, RoleEnum = nameof(RoleEnum.Admin) };
        var current = FakeProxy<ICurrentUserHelper>.Create((_, _) => admin);
        var club = FakeProxy<IClubPointIntegrationService>.Create();
        var trip = FakeProxy<ITripService>.Create((method, _) => method.Name == nameof(ITripService.DiscardBundledTripAsync)
            ? Task.FromResult(new BaseResultDto(true)) : null);
        var service = new PansionReserveService(db, null!, _fixture.Mapper, null!, null!, null!, null!, null!,
            current.Instance, null!, null!, club.Instance, Microsoft.Extensions.Logging.Abstractions.NullLogger<PansionReserveService>.Instance, trip.Instance);
        var detail = await service.FindAsyncVDto(stay.Id);
        Assert.Equal(venue.Name, detail.Data.Pansion.Name);
        Assert.False(detail.Data.IsReserved);
        Assert.Equal(stay.PaymentPrice, detail.Data.PaymentPrice);

        var cancel = new PansionReserveCancelDto { Id = stay.Id, IsCancel = true, IsReserved = false, CancelDetail = "درخواست مشتری" };
        var payment = new Entities.Entities.Payment
        {
            UserId = stay.BookerId, Amount = stay.PaymentPrice, CreateDate = DateTime.Now, IsOnline = true,
            CallBackTypeLabel = nameof(PaymentCallbackTypeEnum.PansionReserve), CallBackId = stay.Id.ToString(),
            GatewayStatus = PaymentAttemptRules.VerifyingGatewayStatus
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync();
        Assert.False((await service.UpdatePansionReserveCancelDto(cancel)).IsSuccess);
        Assert.False(await db.PansionReserves.AnyAsync(r => r.Id == stay.Id && r.IsCancel));
        Assert.Empty(trip.Proxy.Calls);
        payment.IsSuccess = false;
        await db.SaveChangesAsync();

        Assert.True((await service.UpdatePansionReserveCancelDto(cancel)).IsSuccess);
        cancel.CancelDetail = "درخواست تکراری";
        Assert.True((await service.UpdatePansionReserveCancelDto(cancel)).IsSuccess);
        Assert.False((await service.PansionReservePaymentCallback(stay.Id)).IsSuccess);
        var saved = await db.PansionReserves.AsNoTracking().SingleAsync(r => r.Id == stay.Id);
        Assert.True(saved.IsCancel);
        Assert.NotNull(saved.CancelDate);
        Assert.Equal("درخواست مشتری", saved.CancelDetail);
        Assert.False(saved.IsReserved);
        Assert.Equal(stay.PaymentPrice, saved.PaymentPrice);
        Assert.Empty(club.Proxy.Calls);
        Assert.Equal(nameof(ITripService.DiscardBundledTripAsync), Assert.Single(trip.Proxy.Calls));
        Assert.False(await db.ReservationRefundRequests.AnyAsync(r => r.Kind == "pansion" && r.ReserveId == stay.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PansionTimeChange_PreservesTheStayUntilBookerAcceptance(bool daycare)
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var db = _fixture.NewContext();
        var pet = new UserPet { UserId = seed.OtherUserId, PetId = seed.PetId, Name = "reschedule pet" };
        db.UserPets.Add(pet);
        await db.SaveChangesAsync();
        var venue = new Pansion { Name = "stay", ProviderId = seed.ProviderId, CityId = seed.CityId, StateId = seed.StateId,
            Active = true, Approve = true, OpenHour = "08:00", CloseHour = "18:00" };
        db.Pansions.Add(venue);
        await db.SaveChangesAsync();
        var original = DateTime.Today.AddDays(6);
        var earlier = original.AddDays(-2);
        var r = new PansionReserve { PansionId = venue.Id, BookerId = seed.OtherUserId, UserPetId = pet.Id,
            IsReserved = true, StatusId = 47, FromDate = daycare ? null : original, ToDate = daycare ? null : original.AddDays(2),
            SchoolCreateDate = daycare ? original : null, StartTime = daycare ? "10:00" : null, EndTime = daycare ? "12:30" : null };
        db.PansionReserves.Add(r);
        await db.SaveChangesAsync();
        var service = new StaySchoolReserveCompletion(db);
        var proposal = new StaySchoolRescheduleDto { NewDate = earlier, NewStartTime = daycare ? "13:15" : null };
        Assert.False((await service.RescheduleAsync("pansion", r.Id, seed.OtherUserId, proposal)).IsSuccess);
        if (daycare)
            Assert.False((await service.RescheduleAsync("pansion", r.Id, seed.OwnerUserId,
                new StaySchoolRescheduleDto { NewDate = earlier, NewStartTime = "17:30" })).IsSuccess);
        var proposed = await service.RescheduleAsync("pansion", r.Id, seed.OwnerUserId, proposal);
        Assert.True(proposed.IsSuccess, string.Join("; ", proposed.Messages.Select(message => message.Item1)));
        Assert.False((await service.GetPendingForBookerAsync("pansion", r.Id, seed.OwnerUserId)).IsSuccess);
        var pending = (await service.GetPendingForBookerAsync("pansion", r.Id, seed.OtherUserId)).Data;
        Assert.Equal(daycare ? original.AddHours(10) : original, pending.CurrentStart);
        Assert.Equal(daycare ? earlier.AddHours(13).AddMinutes(15) : earlier, pending.ProposedStart);
        var unchanged = await db.PansionReserves.AsNoTracking().SingleAsync(x => x.Id == r.Id);
        Assert.Equal(original, daycare ? unchanged.SchoolCreateDate : unchanged.FromDate);
        if (daycare)
        {
            var overlap = new PansionReserve { PansionId = venue.Id, BookerId = seed.OtherUserId, UserPetId = pet.Id,
                IsReserved = true, StatusId = 47, FromDate = earlier, ToDate = earlier.AddDays(1) };
            db.PansionReserves.Add(overlap);
            await db.SaveChangesAsync();
            Assert.False((await service.DecideRescheduleAsync("pansion", r.Id, pending.Id, seed.OtherUserId, true)).IsSuccess);
            Assert.Equal(original, (await db.PansionReserves.AsNoTracking().SingleAsync(x => x.Id == r.Id)).SchoolCreateDate);
            await db.PansionReserves.Where(x => x.Id == overlap.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsCancel, true));
            Assert.True((await service.RescheduleAsync("pansion", r.Id, seed.OwnerUserId, proposal)).IsSuccess);
            pending = (await service.GetPendingForBookerAsync("pansion", r.Id, seed.OtherUserId)).Data;
        }
        Assert.True((await service.DecideRescheduleAsync("pansion", r.Id, pending.Id, seed.OtherUserId, true)).IsSuccess);
        var moved = await db.PansionReserves.AsNoTracking().SingleAsync(x => x.Id == r.Id);
        Assert.Equal(earlier, daycare ? moved.SchoolCreateDate : moved.FromDate);
        if (daycare)
        {
            Assert.Equal("13:15", moved.StartTime);
            Assert.Equal("15:45", moved.EndTime);
        }
        else
            Assert.Equal(earlier.AddDays(2), moved.ToDate);
    }

    [Fact]
    public async Task FirstInPersonAppointment_StaysUnscheduledUntilAccepted()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var db = _fixture.NewContext();
        var school = new School { Name = "individual", ProviderId = seed.ProviderId, CityId = seed.CityId, StateId = seed.StateId,
            Active = true, Approve = true };
        db.Schools.Add(school);
        await db.SaveChangesAsync();
        var course = new SchoolCourse { Name = "private lesson", SchoolId = school.Id, CourseTypeId = 3, SessionDurationMinutes = 60, Active = true };
        db.SchoolCourses.Add(course);
        await db.SaveChangesAsync();
        var reserve = new SchoolReserve { SchoolCourseId = course.Id, UserPetId = seed.PetId, BookerId = seed.OtherUserId, IsReserved = true, StatusId = 2 };
        db.SchoolReserves.Add(reserve);
        await db.SaveChangesAsync();
        var service = new StaySchoolReserveCompletion(db);
        var target = DateTime.Today.AddDays(3).AddHours(14);
        var proposal = await service.RescheduleAsync("school", reserve.Id, seed.OwnerUserId, new StaySchoolRescheduleDto { NewDate = target });
        Assert.True(proposal.IsSuccess);
        var pending = (await service.GetPendingForBookerAsync("school", reserve.Id, seed.OtherUserId)).Data;
        Assert.Null(pending.CurrentStart);
        Assert.Equal(target, pending.ProposedStart);
        Assert.Null((await db.SchoolReserves.AsNoTracking().SingleAsync(x => x.Id == reserve.Id)).ScheduledAt);
        Assert.True((await service.DecideRescheduleAsync("school", reserve.Id, pending.Id, seed.OtherUserId, true)).IsSuccess);
        Assert.Equal(target, (await db.SchoolReserves.AsNoTracking().SingleAsync(x => x.Id == reserve.Id)).ScheduledAt);
    }

    [Fact]
    public async Task SchoolTimeChange_UsesFirstSessionAsCurrentAndMovesOnlyThisEnrollment()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var db = _fixture.NewContext();
        var school = new School { Name = "group", ProviderId = seed.ProviderId, CityId = seed.CityId, StateId = seed.StateId,
            Active = true, Approve = true };
        db.Schools.Add(school);
        await db.SaveChangesAsync();
        var course = new SchoolCourse { Name = "group lesson", SchoolId = school.Id, Capacity = 1, SessionDurationMinutes = 45, Active = true };
        db.SchoolCourses.Add(course);
        await db.SaveChangesAsync();
        var sessionDay = DateTime.Today.AddDays(7);
        db.SchoolCourseSessions.Add(new SchoolCourseSession { SchoolCourseId = course.Id, SessionDate = sessionDay,
            StartTime = "15:10", EndTime = "15:55", Active = true });
        var reserve = new SchoolReserve { SchoolCourseId = course.Id, UserPetId = seed.PetId, BookerId = seed.OtherUserId, IsReserved = true, StatusId = 2 };
        db.SchoolReserves.Add(reserve);
        await db.SaveChangesAsync();
        var service = new StaySchoolReserveCompletion(db);
        var target = sessionDay.AddDays(-2).AddHours(9);
        var request = new StaySchoolRescheduleDto { NewDate = target };
        Assert.True((await service.RescheduleAsync("school", reserve.Id, seed.OwnerUserId, request)).IsSuccess);
        var pending = (await service.GetPendingForBookerAsync("school", reserve.Id, seed.OtherUserId)).Data;
        Assert.Equal(sessionDay.AddHours(15).AddMinutes(10), pending.CurrentStart);
        Assert.True((await service.DecideRescheduleAsync("school", reserve.Id, pending.Id, seed.OtherUserId, false)).IsSuccess);
        Assert.Null((await db.SchoolReserves.AsNoTracking().SingleAsync(x => x.Id == reserve.Id)).ScheduledAt);
        Assert.True((await service.RescheduleAsync("school", reserve.Id, seed.OwnerUserId, request)).IsSuccess);
        pending = (await service.GetPendingForBookerAsync("school", reserve.Id, seed.OtherUserId)).Data;
        Assert.True((await service.DecideRescheduleAsync("school", reserve.Id, pending.Id, seed.OtherUserId, true)).IsSuccess);
        Assert.Equal(target, (await db.SchoolReserves.AsNoTracking().SingleAsync(x => x.Id == reserve.Id)).ScheduledAt);
        Assert.Equal(sessionDay, (await db.SchoolCourseSessions.SingleAsync(x => x.SchoolCourseId == course.Id)).SessionDate);
    }

    [Fact]
    public async Task Pansion_RejectionQueuesRefundWithoutCreditingWallet()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var context = _fixture.NewContext();

        var venue = new Pansion { Name = "refund stay", ProviderId = seed.ProviderId, CityId = seed.CityId,
            StateId = seed.StateId, Active = true, Approve = true };
        context.Pansions.Add(venue); await context.SaveChangesAsync();
        var pet = new UserPet { Name = "refund pet", UserId = seed.OtherUserId, PetId = seed.PetId, Size = "Small" };
        context.UserPets.Add(pet); await context.SaveChangesAsync();
        var reserve = new PansionReserve { PansionId = venue.Id, BookerId = seed.OtherUserId, UserPetId = pet.Id,
            IsReserved = true, StatusId = 47, OwnerDecision = 1, Price = 450000, PaymentPrice = 450000,
            FromDate = DateTime.Today.AddDays(2), ToDate = DateTime.Today.AddDays(3), OwnerApprovalDeadline = DateTime.Now.AddHours(1) };
        context.PansionReserves.Add(reserve); await context.SaveChangesAsync();
        var service = new Application.Services.PansionSrvs.PansionReserveSrv.PansionReserveApprovalService(context,
            FakeProxy<Application.Services.ProductSrvs.WalletSrv.IFace.IWalletService>.Create().Instance,
            FakeProxy<Application.Services.CommonSrv.PushNotificationSrv.Iface.IPushNotificationService>.Create().Instance,
            FakeProxy<Application.Services.PastilClubSrvs.PointEventSrv.Iface.IClubPointIntegrationService>.Create().Instance,
            FakeProxy<Application.Services.TripSrv.TripSrv.Iface.ITripService>.Create().Instance,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Application.Services.PansionSrvs.PansionReserveSrv.PansionReserveApprovalService>.Instance);

        Assert.True((await service.RejectAsync(reserve.Id, "مرکز امکان پذیرش ندارد", null)).IsSuccess);
        Assert.True((await context.PansionReserves.AsNoTracking().SingleAsync(r => r.Id == reserve.Id)).IsCancel);
        var request = Assert.Single(await context.ReservationRefundRequests.AsNoTracking().Where(r => r.Kind == "pansion" && r.ReserveId == reserve.Id).ToListAsync());
        Assert.Equal(450000, request.Amount);
        Assert.Equal("pending", request.Status);
        Assert.Equal(reserve.FromDate, request.DueAt);
        Assert.Null(request.WalletId);
        Assert.False(await context.Wallets.AnyAsync(w => w.Name == request.SourceKey));
    }

    [Fact]
    public async Task Daycare_CannotCompleteBeforeItsActualStartTime()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var context = _fixture.NewContext();
        var r = new PansionReserve { PansionId = 0, BookerId = seed.OtherUserId, UserPetId = seed.PetId,
            IsReserved = true, StatusId = 47, OwnerDecision = 2, Price = 100000, PaymentPrice = 100000,
            SchoolCreateDate = DateTime.Today, StartTime = "23:59", EndTime = "23:59" };
        context.PansionReserves.Add(r); await context.SaveChangesAsync();
        var scope = await new StaySchoolReserveCompletion(context).ScopeAsync("pansion", r.Id);
        Assert.Equal(DateTime.Now.TimeOfDay >= new TimeSpan(23, 59, 0), scope.CanComplete);
    }

    [Theory]
    [InlineData("pansion", 1250000, true)]
    [InlineData("pansion", -1, false)]
    [InlineData("school", 1250000, true)]
    [InlineData("school", -1, false)]
    public async Task ExtraServices_OnlyCommitWithCompletion_AndFinalAmountIsIndependent(string kind, double final, bool succeeds)
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var seed = _fixture.Seed();
        using var context = _fixture.NewContext();

        long venueId, reserveId;
        if (kind == "pansion")
        {
            var venue = new Pansion { Name = "stay", ProviderId = seed.ProviderId, CityId = seed.CityId,
                StateId = seed.StateId, Active = true, Approve = true, CommissionPercent = 20 };
            context.Pansions.Add(venue); await context.SaveChangesAsync();
            var r = new PansionReserve { PansionId = venue.Id, BookerId = seed.OtherUserId, UserPetId = seed.PetId,
                IsReserved = true, StatusId = 47, Price = 1000000, PaymentPrice = 1000000, SiteShare = 200000,
                ProviderShare = 800000, FromDate = DateTime.Today.AddDays(-2), ToDate = DateTime.Today.AddDays(-1) };
            context.PansionReserves.Add(r); await context.SaveChangesAsync();
            venueId = venue.Id; reserveId = r.Id;
        }
        else
        {
            var venue = new School { Name = "school", ProviderId = seed.ProviderId, CityId = seed.CityId,
                StateId = seed.StateId, Active = true, Approve = true, CommissionPercent = 20 };
            context.Schools.Add(venue); await context.SaveChangesAsync();
            var course = new SchoolCourse { SchoolId = venue.Id, Name = "course", Active = true, Price = 1000000 };
            context.SchoolCourses.Add(course); await context.SaveChangesAsync();
            var r = new SchoolReserve { SchoolCourseId = course.Id, BookerId = seed.OtherUserId, UserPetId = seed.PetId,
                IsReserved = true, StatusId = 2, Price = 1000000, PaymentPrice = 1000000, SiteShare = 200000, ProviderShare = 800000 };
            context.SchoolReserves.Add(r); await context.SaveChangesAsync();
            Assert.False(await SettlementSources.ProviderSchoolReserves(context, new[] { seed.ProviderId }).AnyAsync(x => x.Id == r.Id));
            venueId = venue.Id; reserveId = r.Id;
        }
        var service = new StaySchoolReserveCompletion(context);
        var beforeShares = System.Text.Json.JsonSerializer.SerializeToElement((await service.GetAsync(kind, reserveId, seed.OwnerUserId)).Data);
        Assert.False(beforeShares.GetProperty("CommissionCalculated").GetBoolean());
        Assert.Equal(0, beforeShares.GetProperty("SiteShare").GetDouble());
        Assert.Equal(0, beforeShares.GetProperty("FinalProviderShare").GetDouble());
        var catalog = await service.SaveCatalogAsync(kind, venueId, seed.OwnerUserId, null, new ExtraPackageInput { Name = "extra", Price = 400000 });
        Assert.True(catalog.IsSuccess);
        var packageId = await context.ReserveExtraPackages.Where(p => p.Kind == kind && p.VenueId == venueId).Select(p => p.Id).SingleAsync();
        var changes = new ReserveCompletionPackageChanges { AddPackageIds = new[] { packageId } };
        Assert.False((await service.ChangeExtrasAsync(kind, reserveId, changes, seed.OwnerUserId)).IsSuccess);
        var result = await service.CompleteAsync(kind, reserveId, seed.OwnerUserId,
            new ReserveCompleteDto { FinalAmount = final, PackageChanges = changes });
        Assert.Equal(succeeds, result.IsSuccess);
        if (succeeds)
        {
            var shares = System.Text.Json.JsonSerializer.SerializeToElement(result.Data);
            Assert.True(shares.GetProperty("CommissionCalculated").GetBoolean());
            Assert.Equal(250000, shares.GetProperty("FinalSiteShare").GetDouble());
            Assert.Equal(1000000, shares.GetProperty("FinalProviderShare").GetDouble());
            Assert.Equal(750000, shares.GetProperty("SettlementBalance").GetDouble());
        }
        using var verify = _fixture.NewContext();
        Assert.Equal(succeeds, await verify.ReserveExtraPackageItems.AnyAsync(x => x.Kind == kind && x.ReserveId == reserveId && !x.Removed));
        if (kind == "pansion")
        {
            var r = await verify.PansionReserves.FirstAsync(x => x.Id == reserveId);
            Assert.Equal(succeeds, r.DoneDate.HasValue);
            Assert.Equal(succeeds ? 250000 : 200000, r.SiteShare);
            Assert.Equal(1000000, r.Price);
        }
        else
        {
            var r = await verify.SchoolReserves.FirstAsync(x => x.Id == reserveId);
            Assert.Equal(succeeds, r.DoneDate.HasValue);
            Assert.Equal(succeeds ? 250000 : 200000, r.SiteShare);
            Assert.Equal(1000000, r.Price);
        }
        if (succeeds)
            Assert.False((await new StaySchoolReserveCompletion(verify).ChangeExtrasAsync(kind, reserveId,
                new ReserveCompletionPackageChanges { RemovePackageIds = new[] { packageId }, RemovalReason = "after complete" }, null)).IsSuccess);
    }
}
