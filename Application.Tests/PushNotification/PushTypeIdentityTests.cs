using Application.Common.Enumerable.Code;
using Application.Common.PostCommit;
using Application.Services.CommonSrv.PushNotificationSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.CommonSrv.PushSubscriptionSrv.Dto;
using Application.Services.ReservationAutomationSrv;
using Application.Tests.Coach;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Persistence.Context;
using Xunit;

namespace Application.Tests.PushNotification;

public class PushTypeIdentityTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _db;
    public PushTypeIdentityTests(CoachLocalDbFixture db) => _db = db;

    [Fact]
    public async Task TypedAndLabelSends_KeepActualForeignKeys_WhenIdsCollide()
    {
        Assert.True(_db.Available, "SQL LocalDB is required for persisted push identity coverage.");
        var seed = _db.Seed();
        using var context = _db.NewContext();
        var expected = await PatternAsync(context, 10111, nameof(PushTypeEnum.PushClinicReserveApprovalRequired));
        var custom = await PatternAsync(context, 137, "CustomNumericCollision");
        var missing = await PatternAsync(context, (long)PushTypeEnum.PushCoachReserveApprovalRequired, "UnrelatedCoachNumericId");
        var signal = new CapturingSignalR();
        var service = Service(context, signal);
        var future = DateTime.Now.AddDays(1);

        await service.SendPushAsync(PushTypeEnum.PushClinicReserveApprovalRequired, seed.OtherUserId, "typed", sendDate: future);
        await service.SendPushAsync(nameof(PushTypeEnum.PushClinicReserveApprovalRequired), seed.OtherUserId, "label", sendDate: future);
        await service.SendPushAsync((PushTypeEnum)10111, seed.OtherUserId, "undefined-numeric", sendDate: future);
        await service.SendPushAsync("CustomNumericCollision", seed.OtherUserId, "custom", sendDate: future);
        await service.SendPushAsync(PushTypeEnum.PushCoachReserveApprovalRequired, seed.OtherUserId, "must-not-fallback", sendDate: future);

        var rows = await context.PushNotifications.AsNoTracking().Where(n => n.UserId == seed.OtherUserId).ToListAsync();
        Assert.Equal(4, rows.Count);
        Assert.All(rows.Where(n => n.Token1 != "custom"), n => Assert.Equal(expected.Id, n.PushPatternId));
        Assert.Equal(custom.Id, Assert.Single(rows.Where(n => n.Token1 == "custom")).PushPatternId);
        Assert.DoesNotContain(rows, n => n.PushPatternId == missing.Id);
        Assert.All(rows, n => { Assert.False(n.IsSend); Assert.Null(n.Status); Assert.Equal(future, n.SendDate); });
        Assert.Empty(signal.Calls);
    }

    [Fact]
    public async Task SeparateDeliveryAndBatchScopes_PreserveActualLabelAndTemplateMetadata()
    {
        Assert.True(_db.Available, "SQL LocalDB is required for queued delivery identity coverage.");
        var seed = _db.Seed();
        long directId;
        using (var context = _db.NewContext())
        {
            await PatternAsync(context, 10111, nameof(PushTypeEnum.PushClinicReserveApprovalRequired));
            await PatternAsync(context, 137, "CustomNumericCollision");
            var service = Service(context, new CapturingSignalR());
            await service.SendPushAsync(PushTypeEnum.PushClinicReserveApprovalRequired, seed.OtherUserId,
                "direct", "42", sendDate: DateTime.Now.AddMinutes(-1));
            await service.SendPushAsync(PushTypeEnum.PushClinicReserveApprovalRequired, seed.OtherUserId,
                "batch", "43", sendDate: DateTime.Now.AddMinutes(-1));
            directId = await context.PushNotifications.Where(n => n.UserId == seed.OtherUserId && n.Token1 == "direct")
                .Select(n => n.Id).SingleAsync();
        }

        var signal = new CapturingSignalR();
        using (var context = _db.NewContext())
            await Service(context, signal).DeliverAsync(directId);
        using (var context = _db.NewContext())
            await Service(context, signal).SendPushGroupAsync();

        var calls = signal.Calls.Where(call => call.UserId == seed.OtherUserId).ToList();
        Assert.Equal(2, calls.Count);
        Assert.All(calls, call => Assert.Equal(nameof(PushTypeEnum.PushClinicReserveApprovalRequired), call.Type));
        Assert.Contains(calls, call => call.Title == "آزمون هویت direct" && call.Url == "/reserve?kind=clinic&reserveId=42"
            && call.NotificationId == directId.ToString());
        Assert.Contains(calls, call => call.Title == "آزمون هویت batch" && call.Url == "/reserve?kind=clinic&reserveId=43");
    }

    [Fact]
    public async Task MarketingClassification_UsesLogicalLabel_WithoutTreatingCustomNumericCollisionAsMarketing()
    {
        Assert.True(_db.Available, "SQL LocalDB is required for marketing identity coverage.");
        var seed = _db.Seed();
        using var context = _db.NewContext();
        await PatternAsync(context, 10178, nameof(PushTypeEnum.PushAbandonedCart));
        var custom = await PatternAsync(context, (long)PushTypeEnum.PushAbandonedCart, "CustomMarketingNumericCollision");
        context.UserActivityEvents.Add(new UserActivityEvent {
            UserId = seed.OtherUserId, Type = "heartbeat", Platform = "test", CreateDate = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
        var signal = new CapturingSignalR();
        var service = Service(context, signal);
        var future = DateTime.Now.AddDays(1);

        // Recent app activity blocks marketing independently of the current quiet-hours window.
        await service.SendPushAsync(PushTypeEnum.PushAbandonedCart, seed.OtherUserId, "typed-marketing", sendDate: future);
        await service.SendPushAsync(nameof(PushTypeEnum.PushAbandonedCart), seed.OtherUserId, "label-marketing", sendDate: future);
        await service.SendPushAsync((PushTypeEnum)10178, seed.OtherUserId, "numeric-marketing", sendDate: future);
        await service.SendPushAsync("CustomMarketingNumericCollision", seed.OtherUserId, "custom", sendDate: future);

        var row = await context.PushNotifications.AsNoTracking().SingleAsync(n => n.UserId == seed.OtherUserId);
        Assert.Equal(custom.Id, row.PushPatternId);
        Assert.Equal("custom", row.Token1);
        Assert.Empty(signal.Calls);
    }

    [Fact]
    public async Task ConcurrentUnpaidReminderClaims_OnlyClaimOnePushPerUser()
    {
        Assert.True(_db.Available, "SQL LocalDB is required for concurrent push claims.");
        var seed = _db.Seed();
        using var context = _db.NewContext();
        var pattern = await PatternAsync(context, 10177, nameof(PushTypeEnum.PushUnpaidReserve));
        var first = new PushNotification { UserId = seed.OtherUserId, PushPatternId = pattern.Id, CreateDate = DateTime.Now };
        var second = new PushNotification { UserId = seed.OtherUserId, PushPatternId = pattern.Id, CreateDate = DateTime.Now };
        var otherUser = new PushNotification { UserId = seed.LikerUserId, PushPatternId = pattern.Id, CreateDate = DateTime.Now };
        context.PushNotifications.AddRange(first, second, otherUser);
        await context.SaveChangesAsync();

        async Task<bool> ClaimAsync(PushNotification push)
        {
            using var worker = _db.NewContext();
            return await ReservationAutomationGuard.TryClaimAsync(worker, pushId: push.Id, unpaidReminderUserId: push.UserId);
        }

        var claims = await Task.WhenAll(ClaimAsync(first), ClaimAsync(second));
        Assert.Single(claims, claimed => claimed);
        Assert.True(await ClaimAsync(otherUser));

        var rows = await context.PushNotifications.AsNoTracking().Where(p => p.UserId == seed.OtherUserId).ToListAsync();
        Assert.Single(rows, p => p.IsSend && p.Status == null);
        Assert.Single(rows, p => p.IsSend && p.Status == false && p.StatusText == "UNPAID_RESERVATION_REMINDER_SUPPRESSED");
    }

    [Fact]
    public async Task UnpaidReservations_QueueOneInitialReminderAndRejectAnOldSecondStage()
    {
        Assert.True(_db.Available, "SQL LocalDB is required for queued reminder checks.");
        var world = await CoachReserveTestKit.BuildWorldAsync(_db);
        var reservations = CoachReserveTestKit.NewReserveService(_db);
        var first = await reservations.CreateAsync(CoachReserveTestKit.Input(world, CoachReserveTestKit.Tomorrow(10)), world.BookerId);
        var second = await reservations.CreateAsync(CoachReserveTestKit.Input(world, CoachReserveTestKit.Tomorrow(12)), world.BookerId);
        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);

        using var context = _db.NewContext();
        await PatternAsync(context, 10177, nameof(PushTypeEnum.PushUnpaidReserve));
        var createdAt = DateTime.Now.AddMinutes(-45);
        await context.CoachReserves.Where(r => r.Id == first.Data.Id || r.Id == second.Data.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.CreateDate, createdAt));
        context.ReservationAutomationSettings.Add(new ReservationAutomationSetting
        {
            Enabled = true, ActivatedAt = createdAt.AddHours(-1),
            PrimaryAdminId = world.Seed.OwnerUserId, BackupAdminId = world.Seed.OtherUserId
        });
        context.ReservationAutomationRules.Add(new ReservationAutomationRule
        {
            Service = "training", Scenario = "payment", Enabled = true,
            InitialMinutes = 0, ReminderMinutes = 10, AdminMinutes = 25, BackupMinutes = 35
        });
        await context.SaveChangesAsync();

        var automation = CoachReserveTestKit.NewAutomation(context);
        Assert.Equal(1, await automation.RunAsync());
        Assert.Equal(0, await automation.RunAsync());
        var delivery = await context.ReservationAutomationDeliveries.AsTracking()
            .SingleAsync(d => d.UserId == world.BookerId && d.Label == nameof(PushTypeEnum.PushUnpaidReserve));
        Assert.Equal(0, delivery.Stage);
        Assert.True(delivery.PushNotificationId.HasValue);
        Assert.True(await ReservationAutomationGuard.AllowAsync(context, pushId: delivery.PushNotificationId));

        delivery.Stage = 1;
        await context.SaveChangesAsync();
        Assert.False(await ReservationAutomationGuard.AllowAsync(context, pushId: delivery.PushNotificationId));
    }

    private static async Task<PushPattern> PatternAsync(DataBaseContext context, long actualId, string label)
    {
        await context.Database.ExecuteSqlInterpolatedAsync($@"
IF NOT EXISTS (SELECT 1 FROM PushTypes WHERE Id={actualId})
BEGIN
    SET IDENTITY_INSERT PushTypes ON;
    INSERT INTO PushTypes(Id,Name,Label) VALUES({actualId},N'identity test',{label});
    SET IDENTITY_INSERT PushTypes OFF;
END");
        var pattern = await context.PushPatterns.AsTracking().SingleOrDefaultAsync(p => p.PushTypeId == actualId);
        if (pattern == null)
        {
            pattern = new PushPattern { PushTypeId = actualId, Title = "آزمون هویت {0}", Body = "پیام {1}",
                Url = "/reserve?kind=clinic&reserveId={1}", Tag = "identity-test", IsActive = true };
            context.PushPatterns.Add(pattern);
            await context.SaveChangesAsync();
        }
        return pattern;
    }

    private static PushNotificationService Service(DataBaseContext context, CapturingSignalR signal) => new(
        context, Options.Create(new VapidKeysOption()), new NoFcmTransport(), signal,
        NullLogger<PushNotificationService>.Instance, new NoPostCommitDelivery());

    private sealed record Delivered(long UserId, string Title, string Url, string? NotificationId, string? Type);
    private sealed class CapturingSignalR : ISignalRPushSender
    {
        public List<Delivered> Calls { get; } = new();
        public Task SendAsync(long userId, string title, string body, string url, string icon, string tag,
            string? notificationId = null, string? type = null)
        {
            Calls.Add(new(userId, title, url, notificationId, type));
            return Task.CompletedTask;
        }
    }

    private sealed class NoFcmTransport : IFcmSender
    {
        public bool IsConfigured => false;
        public Task<PushSendResult> SendAsync(string fcmToken, string title, string body, string url, string icon,
            string tag, string? notificationId = null, string? type = null, long? customerUserId = null, string? customerPayload = null) =>
            throw new InvalidOperationException("No external push transport is permitted in this test.");
    }

    private sealed class NoPostCommitDelivery : IPostCommitQueue
    {
        public bool IsActive => false;
        public void Activate() => throw new InvalidOperationException("Post-commit delivery must not run in this test.");
        public void Deactivate() { }
        public void Add(string name, Func<IServiceProvider, Task> action) =>
            throw new InvalidOperationException("Post-commit delivery must not run in this test.");
        public void Clear() { }
        public void Flush() => throw new InvalidOperationException("Post-commit delivery must not run in this test.");
    }
}
