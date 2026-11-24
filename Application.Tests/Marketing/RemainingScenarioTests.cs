using Application.Common.Dto.Result;
using Application.Services.ClinicSrvs.ClinicReserveSrv.Dto;
using Application.Services.ClinicSrvs.ClinicReserveSrv.Iface;
using Application.Services.CoachSrvs.CoachReserveSrv.Iface;
using Application.Services.GroomerSrvs.GroomerReserveSrv.Iface;
using Application.Services.MarketingSrv;
using Application.Services.MarketingSrv.Workflows;
using Application.Services.Accounting.UserPetSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Common.Enumerable.Code;
using Microsoft.Extensions.Logging;
using Application.Tests.Coach;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Entities.Entities.CoachField;
using Entities.Entities.NotificationWorkflowField;
using Entities.Entities.PansionField;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Persistence.Context;
using System.Reflection;
using Xunit;

namespace Application.Tests.Marketing;

public class RemainingScenarioTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _db;
    public RemainingScenarioTests(CoachLocalDbFixture db) => _db = db;
    private CoachLocalDbFixture.SeedData Seed() { Assert.True(_db.Available, "SQL LocalDB must be available; these are real database tests."); return _db.Seed(); }

    [Fact]
    public async Task TrainingProgress_RequiresOwner_StopsWhenNextSessionIsPlanned_AndPreventsDoubleBooking()
    {
        var seed = Seed(); using var db = _db.NewContext();
        var coach = new Entities.Entities.CoachField.Coach { Name = "مربی تست", OwnerId = seed.OwnerUserId, CityId = seed.CityId, MaxConcurrentPets = 1, Active = true, Approved = true, CreateDate = DateTime.Now };
        var pet = new UserPet { UserId = seed.OtherUserId, PetId = seed.PetId, Name = "پت", Birthday = DateTime.Now.AddYears(-2), Active = true };
        db.Coaches.Add(coach); db.UserPets.Add(pet); await db.SaveChangesAsync();
        var reserve = new CoachReserve { CoachId = coach.Id, BookerId = seed.OtherUserId, UserPetId = pet.Id, DoDate = DateTime.Now.AddDays(-20), EndDate = DateTime.Now.AddDays(-20).AddHours(1),
            DurationMinutes = 60, SessionCount = 3, Mode = 39, Status = 1, OwnerDecision = 2, IsReserved = true, CreateDate = DateTime.Now.AddDays(-21) };
        db.CoachReserves.Add(reserve); await db.SaveChangesAsync();
        var service = new NotificationWorkflowService(db);
        var first = new TrainingSessionInput { SessionNumber = 1, ScheduledAt = reserve.DoDate, Completed = true };
        Assert.False((await service.SaveSessionAsync(reserve.Id, first, seed.OtherUserId)).IsSuccess);
        Assert.True((await service.SaveSessionAsync(reserve.Id, first, seed.OwnerUserId)).IsSuccess);
        Assert.True((await service.SaveSessionAsync(reserve.Id, first, seed.OwnerUserId)).IsSuccess);
        Assert.Single(await db.CoachTrainingSessions.Where(s => s.CoachReserveId == reserve.Id).ToListAsync());
        var old = DateTime.UtcNow.AddDays(-11);
        await db.CoachTrainingSessions.Where(s => s.CoachReserveId == reserve.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAtUtc, old));
        var key = $"coach-progress:{reserve.Id}:1:{old.ToLocalTime().Ticks}";
        Assert.True(await SixScenarioEligibility.IsCurrentAsync(db, key, seed.OtherUserId));
        var future = DateTime.Now.Date.AddDays(2).AddHours(12);
        var weekday = new WeekDay { Name = "روز تست", Number = Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveRules.WeekDayNumber(future) };
        db.WeekDays.Add(weekday); await db.SaveChangesAsync();
        db.CoachTimes.Add(new CoachTime { CoachId = coach.Id, WeekDayId = weekday.Id, StartTime = "08:00", EndTime = "18:00", Active = true, Capacity = 1 }); await db.SaveChangesAsync();
        Assert.True((await service.SaveSessionAsync(reserve.Id, new TrainingSessionInput { SessionNumber = 2, ScheduledAt = future }, seed.OwnerUserId)).IsSuccess);
        Assert.False(await SixScenarioEligibility.IsCurrentAsync(db, key, seed.OtherUserId));
        Assert.False((await service.SaveSessionAsync(reserve.Id, new TrainingSessionInput { SessionNumber = 3, ScheduledAt = future }, seed.OwnerUserId)).IsSuccess);
        Assert.False((await service.SessionsAsync(reserve.Id, seed.LikerUserId)).IsSuccess);
        Assert.True((await service.SessionsAsync(reserve.Id, seed.OtherUserId)).IsSuccess);
    }

    [Fact]
    public async Task Boarding_RequiresArrivalAndPhoto_UpdatesOneDailyReport_AndProtectsCustomerFeed()
    {
        var seed = Seed(); using var db = _db.NewContext();
        var today = MarketingQuietHours.TehranNow().Date;
        var pansion = new Pansion { Name = "اقامت تست", ProviderId = seed.ProviderId, StateId = seed.StateId, CityId = seed.CityId, Active = true, Approve = true };
        var pet = new UserPet { UserId = seed.OtherUserId, PetId = seed.PetId, Name = "پت تست", Birthday = DateTime.Now.AddYears(-1), Active = true };
        db.Pansions.Add(pansion); db.UserPets.Add(pet); await db.SaveChangesAsync();
        var reserve = new PansionReserve { PansionId = pansion.Id, BookerId = seed.OtherUserId, UserPetId = pet.Id, FromDate = today.AddDays(-1), ToDate = today.AddDays(2),
            StatusId = 47, IsReserved = true, OwnerDecision = 2, CreateDate = DateTime.Now };
        db.PansionReserves.Add(reserve); await db.SaveChangesAsync();
        await db.Pictures.Where(p => p.Id == seed.PictureIds[0]).ExecuteUpdateAsync(p => p.SetProperty(x => x.Extension, ".jpg").SetProperty(x => x.GuidName, "report"));
        var service = new NotificationWorkflowService(db);
        var report = new StayEventInput { Kind = PansionStayEventKind.DailyReport, PictureId = seed.PictureIds[0], Text = "گزارش واقعی امروز" };
        Assert.False((await service.SaveStayEventAsync(reserve.Id, report, seed.OwnerUserId)).IsSuccess);
        Assert.False((await service.SaveStayEventAsync(reserve.Id, new StayEventInput { Kind = PansionStayEventKind.Arrival }, seed.OtherUserId)).IsSuccess);
        var arrival = await service.SaveStayEventAsync(reserve.Id, new StayEventInput { Kind = PansionStayEventKind.Arrival }, seed.OwnerUserId);
        Assert.True(arrival.IsSuccess);
        Assert.Equal(arrival.Data.Id, (await service.SaveStayEventAsync(reserve.Id, new StayEventInput { Kind = PansionStayEventKind.Arrival }, seed.OwnerUserId)).Data.Id);
        Assert.False((await service.SaveStayEventAsync(reserve.Id, new StayEventInput { Kind = PansionStayEventKind.DailyReport }, seed.OwnerUserId)).IsSuccess);
        var saved = await service.SaveStayEventAsync(reserve.Id, report, seed.OwnerUserId);
        Assert.True(saved.IsSuccess);
        report.Text = "اصلاح همان گزارش";
        Assert.Equal(saved.Data.Id, (await service.SaveStayEventAsync(reserve.Id, report, seed.OwnerUserId)).Data.Id);
        Assert.Equal(2, await db.PansionStayEvents.CountAsync(e => e.PansionReserveId == reserve.Id));
        Assert.Equal(2, (await service.MyStayFeedAsync(seed.OtherUserId)).Data.Count);
        Assert.Empty((await service.MyStayFeedAsync(seed.LikerUserId)).Data);
        Assert.False((await service.StayEventsAsync(reserve.Id, seed.LikerUserId)).IsSuccess);
        Assert.True(await SixScenarioEligibility.IsCurrentAsync(db, "stay-event:" + arrival.Data.Id, seed.OtherUserId));
        await db.PansionReserves.Where(r => r.Id == reserve.Id).ExecuteUpdateAsync(r => r.SetProperty(x => x.IsCancel, true));
        Assert.False(await SixScenarioEligibility.IsCurrentAsync(db, "stay-event:" + arrival.Data.Id, seed.OtherUserId));
    }

    [Fact]
    public async Task Resolution_IsAdminOnly_Idempotent_AndBoundToTheCurrentReport()
    {
        var seed = Seed(); using var db = _db.NewContext();
        var admin = new User { FirstName = "ادمین", Mobile = "091" + Random.Shared.NextInt64(10000000, 99999999), RoleId = 2 };
        db.Users.Add(admin); await db.SaveChangesAsync();
        var reported = DateTime.Now.AddHours(-1);
        var order = new ProductOrder { Id = Guid.NewGuid().ToString(), OrderCode = "TEST", UserId = seed.OtherUserId, UserReceived = false, UserReceivedDate = reported, IsPaid = true, CreateDate = DateTime.Now.AddDays(-1), Price = 120000 };
        db.ProductOrders.Add(order); await db.SaveChangesAsync();
        var service = new NotificationWorkflowService(db);
        var input = new DeliveryResolutionInput { ReportedAt = reported, Result = "با مشتری هماهنگ شد و پیگیری انجام شد." };
        Assert.False((await service.ResolveDeliveryAsync(order.Id, input, seed.OwnerUserId)).IsSuccess);
        var resolution = await service.ResolveDeliveryAsync(order.Id, input, admin.Id);
        Assert.True(resolution.IsSuccess);
        Assert.Equal(resolution.Data.Id, (await service.ResolveDeliveryAsync(order.Id, input, admin.Id)).Data.Id);
        Assert.True(await SixScenarioEligibility.IsCurrentAsync(db, "delivery-resolution:" + resolution.Data.Id, seed.OtherUserId));
        Assert.False((await service.DeliveryResolutionAsync(order.Id, seed.LikerUserId)).IsSuccess);
        Assert.Equal(120000, (await db.ProductOrders.SingleAsync(o => o.Id == order.Id)).Price);
        await db.ProductOrders.Where(o => o.Id == order.Id).ExecuteUpdateAsync(o => o.SetProperty(x => x.UserReceivedDate, (DateTime?)reported.AddMinutes(30)));
        Assert.False(await SixScenarioEligibility.IsCurrentAsync(db, "delivery-resolution:" + resolution.Data.Id, seed.OtherUserId));
        Assert.Null((await service.DeliveryResolutionAsync(order.Id, seed.OtherUserId)).Data);
        Assert.False((await service.ResolveDeliveryAsync(order.Id, input, admin.Id)).IsSuccess);
    }

    [Fact]
    public async Task Campaign_NeedsExplicitApproval_TargetsPetType_AndDeduplicatesSeason()
    {
        var seed = Seed(); using var db = _db.NewContext();
        var admin = new User { FirstName = "ادمین کمپین", Mobile = "091" + Random.Shared.NextInt64(10000000, 99999999), RoleId = 2 };
        db.Users.Add(admin); db.UserPets.Add(new UserPet { UserId = seed.OtherUserId, PetId = seed.PetId, Name = "پت", Active = true, Birthday = DateTime.Now.AddYears(-1) }); await db.SaveChangesAsync();
        var service = new NotificationWorkflowService(db);
        var input = new CampaignInput { Kind = NotificationCampaignKind.SeasonalHealth, PetTypeId = seed.PetId, Title = "مراقبت فصل", Body = "برنامه مراقبت {pet} را با دامپزشک مرور کن.", StartsAt = DateTimeOffset.UtcNow.AddMinutes(-1), EndsAt = DateTimeOffset.UtcNow.AddHours(1) };
        Assert.False((await service.CreateCampaignAsync(input, seed.OtherUserId)).IsSuccess);
        var created = await service.CreateCampaignAsync(input, admin.Id);
        Assert.True(created.IsSuccess);
        Assert.False(created.Data.Active);
        Assert.False(await SixScenarioEligibility.IsCurrentAsync(db, "campaign:" + created.Data.Id, seed.OtherUserId));
        Assert.False((await service.SetCampaignActiveAsync(created.Data.Id, true, seed.OtherUserId)).IsSuccess);
        Assert.True((await service.SetCampaignActiveAsync(created.Data.Id, true, admin.Id)).IsSuccess);
        Assert.True(await SixScenarioEligibility.IsCurrentAsync(db, "campaign:" + created.Data.Id, seed.OtherUserId));
        Assert.False(await SixScenarioEligibility.IsCurrentAsync(db, "campaign:" + created.Data.Id, seed.LikerUserId));
        Assert.False((await service.CreateCampaignAsync(input, admin.Id)).IsSuccess);
        await service.SetCampaignActiveAsync(created.Data.Id, false, admin.Id);
        Assert.False(await SixScenarioEligibility.IsCurrentAsync(db, "campaign:" + created.Data.Id, seed.OtherUserId));
    }

    [Fact]
    public async Task HolidayCampaign_RequiresBoardingIntent_StopsAtBooking()
    {
        var seed = Seed(); using var db = _db.NewContext();
        var admin = new User { RoleId = 2, FirstName = "ادمین", Mobile = "091" + Random.Shared.NextInt64(10000000, 99999999) };
        db.Users.Add(admin); db.UserPets.Add(new UserPet { UserId = seed.OtherUserId, PetId = seed.PetId, Active = true, Name = "پت", Birthday = DateTime.Now.AddYears(-1) }); await db.SaveChangesAsync();
        var today = MarketingQuietHours.TehranNow().Date;
        var service = new NotificationWorkflowService(db);
        var camp = await service.CreateCampaignAsync(new CampaignInput { Kind = NotificationCampaignKind.BoardingHoliday, Title = "تعطیلات تست", Body = "اقامت {pet} را پیش از سفر بررسی کن.",
            StartsAt = DateTimeOffset.UtcNow.AddMinutes(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(10), HolidayFrom = today.AddDays(20), HolidayTo = today.AddDays(24) }, admin.Id);
        Assert.True(camp.IsSuccess); await service.SetCampaignActiveAsync(camp.Data.Id, true, admin.Id);
        var key = "campaign:" + camp.Data.Id;
        Assert.False(await SixScenarioEligibility.IsCurrentAsync(db, key, seed.OtherUserId));
        db.UserActivityEvents.Add(new UserActivityEvent { UserId = seed.OtherUserId, Type = "screen", Screen = "/pansion/pansion-1", CreateDate = DateTime.UtcNow }); await db.SaveChangesAsync();
        Assert.True(await SixScenarioEligibility.IsCurrentAsync(db, key, seed.OtherUserId));
        db.PansionReserves.Add(new PansionReserve { BookerId = seed.OtherUserId, FromDate = today.AddDays(20), ToDate = today.AddDays(24), CreateDate = DateTime.Now }); await db.SaveChangesAsync();
        Assert.False(await SixScenarioEligibility.IsCurrentAsync(db, key, seed.OtherUserId));
    }

    [Fact]
    public async Task CapacityProbe_InspectsAllSevenDays_AndNeverTreatsApiFailureAsFull()
    {
        var seed = Seed(); using var db = _db.NewContext();
        var venue = new Entities.Entities.ClinicField.Clinic { Name = "کلینیک ظرفیت", OwnerId = seed.OwnerUserId, CityId = seed.CityId, Active = true, Approved = true };
        db.Clinics.Add(venue); await db.SaveChangesAsync();
        var service = new ClinicService { ClinicId = venue.Id, Active = true, Approved = true };
        db.ClinicServices.Add(service); await db.SaveChangesAsync();
        db.ClinicServicePackages.Add(new ClinicServicePackage { ClinicServiceId = service.Id, Name = "بسته", Active = true }); await db.SaveChangesAsync();
        var dates = new List<DateTime>(); var available = 0; var succeeds = true;
        var clinic = Proxy<IClinicReserveService>((method, args) => {
            Assert.Equal("GetAvailabilityAsync", method.Name); dates.Add((DateTime)args[1]);
            return Task.FromResult(new BaseResultDto<ClinicAvailabilityDto>(succeeds, new ClinicAvailabilityDto { Slots = new() { new ClinicAvailabilitySlotDto { Available = available } } }));
        });
        var probe = new UpcomingCapacityProbe(db, clinic, Proxy<ICoachReserveService>((_, _) => throw new Exception("unexpected coach call")), Proxy<IGroomerReserveService>((_, _) => throw new Exception("unexpected groomer call")));
        var from = DateTime.Today.AddDays(2);
        Assert.False(await probe.HasAvailabilityAsync("clinic", venue.Id, from));
        Assert.Equal(7, dates.Distinct().Count());
        available = 1; Assert.True(await probe.HasAvailabilityAsync("clinic", venue.Id, from));
        succeeds = false; Assert.Null(await probe.HasAvailabilityAsync("clinic", venue.Id, from));
    }

    private static T Proxy<T>(Func<MethodInfo, object[], object> call) where T : class
    {
        var proxy = DispatchProxy.Create<T, ApiProxy>(); ((ApiProxy)(object)proxy).Call = call; return proxy;
    }

    [Fact]
    public async Task ArrivalAndResolvedReport_DispatchOnce_WithoutTheObsoleteAcknowledgement()
    {
        var seed = Seed(); using var db = _db.NewContext();
        var admin = new User { FirstName = "ادمین", Mobile = "091" + Random.Shared.NextInt64(10000000, 99999999), RoleId = 2 };
        var pet = new UserPet { Name = "پت گزارش", UserId = seed.OtherUserId, PetId = seed.PetId, Birthday = DateTime.Now.AddYears(-1), Active = true };
        var pansion = new Pansion { Name = "پانسیون گزارش", ProviderId = seed.ProviderId, StateId = seed.StateId, CityId = seed.CityId };
        db.Users.Add(admin); db.UserPets.Add(pet); db.Pansions.Add(pansion); await db.SaveChangesAsync();
        var today = MarketingQuietHours.TehranNow().Date;
        var stay = new PansionReserve { PansionId = pansion.Id, BookerId = seed.OtherUserId, UserPetId = pet.Id, IsReserved = true, OwnerDecision = 2, StatusId = 47, FromDate = today.AddDays(-1), ToDate = today.AddDays(2), CreateDate = DateTime.Now };
        var order = new ProductOrder { Id = Guid.NewGuid().ToString(), OrderCode = "ACKTEST", UserId = seed.OtherUserId, IsPaid = true, UserReceived = false, UserReceivedDate = DateTime.Now.AddHours(-1), CreateDate = DateTime.Now };
        db.PansionReserves.Add(stay); db.ProductOrders.Add(order); await db.SaveChangesAsync();
        var workflow = new NotificationWorkflowService(db);
        Assert.True((await workflow.SaveStayEventAsync(stay.Id, new StayEventInput { Kind = PansionStayEventKind.Arrival }, seed.OwnerUserId)).IsSuccess);
        Assert.True((await workflow.ResolveDeliveryAsync(order.Id, new DeliveryResolutionInput { ReportedAt = order.UserReceivedDate.Value, Result = "نتیجه واقعی پیگیری ثبت شد." }, admin.Id)).IsSuccess);
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = await System.IO.File.ReadAllTextAsync(System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../scripts/MessageMapPushTemplates.sql")));
        await command.ExecuteNonQueryAsync();
        var log = new CollectorLog();
        var messages = new MessageAutomationService(db, new MemoryPush(db), log, new NoGift());
        await messages.RunAsync(); await messages.RunAsync();
        Assert.Equal(2, await db.PushNotifications.CountAsync(n => n.UserId == seed.OtherUserId && (n.PushPattern.PushType.Label == "PushAutomationAFT10" || n.PushPattern.PushType.Label == "PushAutomationAFT7Variant2")));
        Assert.False(await db.PushNotifications.AnyAsync(n => n.UserId == seed.OtherUserId && n.PushPattern.PushType.Label == "PushAutomationAFT7"));
        Assert.Empty(log.Errors);
    }

    private sealed class NoGift : IPetProfileClubGift
    {
        public Task<bool> GrantAsync(long userId, long userPetId) => Task.FromResult(false);
        public Task<BaseResultDto<PetProfileGiftStatusDto>> GetStatusAsync(long userId, CancellationToken cancellationToken = default) => Task.FromResult(new BaseResultDto<PetProfileGiftStatusDto>(true, new PetProfileGiftStatusDto()));
    }
    private sealed class MemoryPush(DataBaseContext db) : IPushNotificationService
    {
        public async Task SendPushAsync(PushTypeEnum pushType, long userId, string token1 = null, string token2 = null, string token3 = null, string token4 = null, string token5 = null, DateTime? sendDate = null)
        {
            var pattern = await db.PushPatterns.SingleAsync(p => p.PushTypeId == (long)pushType);
            db.PushNotifications.Add(new Entities.Entities.PushNotification { UserId = userId, PushPatternId = pattern.Id, CreateDate = DateTime.Now, Token1 = token1, Token2 = token2, Token3 = token3, Token4 = token4, Token5 = token5 });
            await db.SaveChangesAsync();
        }
        public async Task SendPushAsync(string pushPatternLabel, long userId, string token1 = null, string token2 = null, string token3 = null, string token4 = null, string token5 = null, DateTime? sendDate = null)
        {
            var pattern = await db.PushPatterns.SingleAsync(p => p.PushType.Label == pushPatternLabel);
            db.PushNotifications.Add(new Entities.Entities.PushNotification { UserId = userId, PushPatternId = pattern.Id, CreateDate = DateTime.Now, Token1 = token1, Token2 = token2, Token3 = token3, Token4 = token4, Token5 = token5 });
            await db.SaveChangesAsync();
        }
        public Task SendPushGroupAsync(int pageSize = 100) => Task.CompletedTask;
        public Task DeliverAsync(long pushNotificationId) => Task.CompletedTask;
    }
    private sealed class CollectorLog : ILogger<MessageAutomationService>
    {
        public List<string> Errors { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter)
        { if (level >= LogLevel.Error) Errors.Add(formatter(state, error) + error); }
    }
    public class ApiProxy : DispatchProxy
    {
        public Func<MethodInfo, object[], object> Call { get; set; } = null!;
        protected override object Invoke(MethodInfo? targetMethod, object?[]? args) => Call(targetMethod!, args!);
    }
}
