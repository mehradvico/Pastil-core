using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Services.Accounting.UserPetSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.MarketingSrv;
using Application.Tests.Coach;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Persistence.Context;
using Xunit;
using Xunit.Abstractions;

namespace Application.Tests.Marketing;

public class MessageAutomationRulesTests
{
    [Theory]
    [InlineData("//evil.example")]
    [InlineData("https://evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("/path\r\nheader")]
    public void EventTargets_RejectNonLocalOrMalformedPaths(string path) => Assert.Throws<ArgumentException>(() => MessageAutomationRules.EventPath(path, "event"));

    [Fact]
    public void EventKey_PreservesExistingQuery_AndEscapesIdentifiers()
    {
        Assert.Equal("/reserve?tab=orders&notification_event=order%3A1%26other", MessageAutomationRules.EventPath("/reserve?tab=orders", "order:1&other"));
        var due = new DateTime(2026, 11, 19, 12, 0, 0);
        Assert.False(MessageAutomationRules.InWindow(due.AddTicks(-1), due, TimeSpan.FromMinutes(10)));
        Assert.True(MessageAutomationRules.InWindow(due, due, TimeSpan.FromMinutes(10)));
        Assert.False(MessageAutomationRules.InWindow(due.AddMinutes(10), due, TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void MarketingClassification_LeavesTransactionalRemindersOutsideCaps()
    {
        Assert.True(MarketingPushPolicy.Applies(93, null));
        Assert.True(MarketingPushPolicy.Applies(181, "automation-marketing-onb-2-181"));
        Assert.False(MarketingPushPolicy.Applies(192, "automation-res-4-192"));
    }

    [Fact]
    public void Marketing_UsesRollingDayAndWeek_NotCalendarMidnight()
    {
        var now = new DateTime(2026, 11, 19, 0, 5, 0);
        Assert.False(MarketingPushPolicy.WithinAllowance(new[] { now.AddMinutes(-10) }, now));
        Assert.True(MarketingPushPolicy.WithinAllowance(new[] { now.AddHours(-24) }, now));
        Assert.False(MarketingPushPolicy.WithinAllowance(new[] { now.AddDays(-2), now.AddDays(-3), now.AddDays(-6) }, now));
        Assert.True(MarketingPushPolicy.WithinAllowance(new[] { now.AddDays(-2), now.AddDays(-3), now.AddDays(-7) }, now));
    }
}

public class MessageAutomationIntegrationTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _db;
    private readonly ITestOutputHelper _output;
    public MessageAutomationIntegrationTests(CoachLocalDbFixture db, ITestOutputHelper output) { _db = db; _output = output; }

    [Fact]
    public async Task DueAppointment_IsDeduplicated_AndCancelledAppointmentDoesNotSend()
    {
        _output.WriteLine("LocalDB available: " + _db.Available);
        Assert.True(_db.Available, "LocalDB is required: this test must exercise SQL translation and persistence.");
        var seed = _db.Seed();
        using var context = _db.NewContext();
        await EnsurePatternAsync(context, 192, "PushAutomationRES4");
        var clinic = new Entities.Entities.ClinicField.Clinic { Name = "کلینیک تست", OwnerId = seed.OwnerUserId, CityId = seed.CityId, Active = true, Approved = true, CreateDate = DateTime.Now };
        var pet = new UserPet { Name = "پت تست", UserId = seed.OtherUserId, PetId = seed.PetId, Birthday = DateTime.Now.AddYears(-1), Active = true };
        context.Clinics.Add(clinic); context.UserPets.Add(pet); await context.SaveChangesAsync();
        var r = new ClinicReserve { BookerId = seed.OtherUserId, ClinicId = clinic.Id, UserPetId = pet.Id, DoDate = DateTime.Now.AddMinutes(90), EndDate = DateTime.Now.AddMinutes(120),
            IsReserved = true, Status = 1, OwnerDecision = 2, Mode = 38, CreateDate = DateTime.Now, PaidDate = DateTime.Now };
        context.ClinicReserves.Add(r); await context.SaveChangesAsync();
        var sender = new RecordingPush(context);
        var log = new ErrorLog();
        var service = new MessageAutomationService(context, sender, log, new NoGift());
        Assert.Equal(1, await service.RunAsync());
        Assert.Equal(0, await service.RunAsync());
        Assert.Empty(log.Errors);
        var message = await context.PushNotifications.SingleAsync(n => n.UserId == seed.OtherUserId);
        Assert.Equal("پت تست", message.Token1);
        Assert.Contains("clinic%3A" + r.Id, message.Token5);
        Assert.True(await MessageAutomationDeliveryGuard.IsCurrentAsync(context, message));
        await context.ClinicReserves.Where(x => x.Id == r.Id).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.DoDate, r.DoDate.AddHours(1))
            .SetProperty(x => x.LastRescheduleDate, (DateTime?)DateTime.Now));
        Assert.False(await MessageAutomationDeliveryGuard.IsCurrentAsync(context, message));
        await context.ClinicReserves.Where(x => x.Id == r.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsCancel, true));
        Assert.False(await MessageAutomationDeliveryGuard.IsCurrentAsync(context, message));
        await context.PushNotifications.Where(n => n.Id == message.Id).ExecuteDeleteAsync();
        Assert.Equal(0, await service.RunAsync());
    }

    [Fact]
    public async Task InactiveTemplate_DoesNotReserveEvent_AndCanBeEnabledLater()
    {
        Assert.True(_db.Available, "LocalDB is required.");
        var seed = _db.Seed();
        using var context = _db.NewContext();
        await EnsurePatternAsync(context, 223, "PushAutomationAFT1", false);
        var clinic = new Entities.Entities.ClinicField.Clinic { Name = "کلینیک تکمیل", OwnerId = seed.OwnerUserId, CityId = seed.CityId, CreateDate = DateTime.Now };
        var pet = new UserPet { Name = "پت", UserId = seed.OtherUserId, PetId = seed.PetId, Birthday = DateTime.Now.AddYears(-1), Active = true };
        context.Clinics.Add(clinic); context.UserPets.Add(pet); await context.SaveChangesAsync();
        context.ClinicReserves.Add(new ClinicReserve { BookerId = seed.OtherUserId, ClinicId = clinic.Id, UserPetId = pet.Id,
            Status = 2, IsReserved = true, DoDate = DateTime.Now.AddHours(-2), EndDate = DateTime.Now.AddHours(-1), DoneDate = DateTime.Now.AddMinutes(-5),
            FinalAmount = 500000, CreateDate = DateTime.Now });
        await context.SaveChangesAsync();
        var service = new MessageAutomationService(context, new RecordingPush(context), NullLogger<MessageAutomationService>.Instance, new NoGift());
        Assert.Equal(0, await service.RunAsync());
        await context.PushPatterns.Where(p => p.PushTypeId == 223).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, true));
        Assert.Equal(1, await service.RunAsync());
    }

    private static async Task EnsurePatternAsync(DataBaseContext context, long type, string label, bool enabled = true)
    {
        await context.Database.ExecuteSqlInterpolatedAsync($@"IF NOT EXISTS(SELECT 1 FROM PushTypes WHERE Id={type}) BEGIN SET IDENTITY_INSERT PushTypes ON; INSERT INTO PushTypes(Id,Name,Label) VALUES({type},N'تست',{label}); SET IDENTITY_INSERT PushTypes OFF; END");
        var pattern = await context.PushPatterns.AsTracking().FirstOrDefaultAsync(p => p.PushTypeId == type);
        if (pattern == null) context.PushPatterns.Add(new PushPattern { PushTypeId = type, Title = "تست", Body = "تست", Url = "{4}", Tag = "automation-test", IsActive = enabled });
        else pattern.IsActive = enabled;
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task ApprovalForDistantAppointment_SendsOnlyLatestDueStage()
    {
        Assert.True(_db.Available, "LocalDB is required.");
        var seed = _db.Seed();
        using var context = _db.NewContext();
        await EnsurePatternAsync(context, 237, "PushAutomationPRV1");
        var venue = new Entities.Entities.ClinicField.Clinic { OwnerId = seed.OwnerUserId, Name = "کلینیک آینده", CityId = seed.CityId, CreateDate = DateTime.Now };
        var pet = new UserPet { UserId = seed.OtherUserId, PetId = seed.PetId, Name = "پت", Birthday = DateTime.Now.AddYears(-1), Active = true };
        context.Clinics.Add(venue); context.UserPets.Add(pet); await context.SaveChangesAsync();
        context.ClinicReserves.Add(new ClinicReserve { ClinicId = venue.Id, UserPetId = pet.Id, BookerId = seed.OtherUserId,
            IsReserved = true, Status = 1, OwnerDecision = 1, DoDate = DateTime.Now.AddDays(10), EndDate = DateTime.Now.AddDays(10).AddHours(1),
            CreateDate = DateTime.Now.AddHours(-11), PaidDate = DateTime.Now.AddHours(-11), OwnerApprovalDeadline = DateTime.Now.AddMinutes(90) });
        await context.SaveChangesAsync();
        var log = new ErrorLog();
        var service = new MessageAutomationService(context, new RecordingPush(context), log, new NoGift());
        await service.RunAsync(); await service.RunAsync();
        Assert.Single(await context.PushNotifications.Where(n => n.UserId == seed.OwnerUserId && n.PushPattern.PushTypeId == 237).ToListAsync());
        Assert.Empty(log.Errors);
    }

    [Fact]
    public async Task TemplatePatch_IsRepeatable_AndOnlyImplementedJourneysAreActive()
    {
        Assert.True(_db.Available, "LocalDB is required.");
        using var context = _db.NewContext();
        var sql = await System.IO.File.ReadAllTextAsync(System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "../../../../scripts/MessageMapPushTemplates.sql")));
        await context.Database.OpenConnectionAsync();
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
        var count = await context.PushPatterns.CountAsync();
        await command.ExecuteNonQueryAsync();
        Assert.Equal(count, await context.PushPatterns.CountAsync());
        Assert.True(await context.PushPatterns.AnyAsync(p => p.PushType.Label == "PushAutomationRES4" && p.IsActive));
        Assert.True(await context.PushPatterns.AnyAsync(p => p.PushType.Label == "PushAutomationAFT10" && p.IsActive));
        Assert.True(await context.PushPatterns.AnyAsync(p => p.PushType.Label == "PushAutomationPRV10" && p.IsActive));
        Assert.True(await context.PushPatterns.AnyAsync(p => p.PushType.Label == "PushAutomationONB2" && p.Tag.StartsWith("automation-marketing-")));
    }

    private sealed class NoGift : IPetProfileClubGift
    {
        public Task<bool> GrantAsync(long userId, long userPetId) => Task.FromResult(false);
        public Task<BaseResultDto<PetProfileGiftStatusDto>> GetStatusAsync(long userId, CancellationToken cancellationToken = default) => Task.FromResult(new BaseResultDto<PetProfileGiftStatusDto>(true, new PetProfileGiftStatusDto()));
    }
    private sealed class ErrorLog : ILogger<MessageAutomationService>
    {
        public List<string> Errors { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? error, Func<TState, Exception?, string> formatter)
        { if (level >= LogLevel.Error) Errors.Add(formatter(state, error) + error); }
    }
    private sealed class RecordingPush(DataBaseContext context) : IPushNotificationService
    {
        public async Task SendPushAsync(PushTypeEnum pushType, long userId, string token1 = null, string token2 = null, string token3 = null, string token4 = null, string token5 = null, DateTime? sendDate = null)
        {
            var pattern = await context.PushPatterns.SingleAsync(p => p.PushTypeId == (long)pushType);
            context.PushNotifications.Add(new Entities.Entities.PushNotification { UserId = userId, PushPatternId = pattern.Id, CreateDate = DateTime.Now, Token1 = token1, Token2 = token2, Token3 = token3, Token4 = token4, Token5 = token5 });
            await context.SaveChangesAsync();
        }
        public async Task SendPushAsync(string pushPatternLabel, long userId, string token1 = null, string token2 = null, string token3 = null, string token4 = null, string token5 = null, DateTime? sendDate = null)
        {
            var pattern = await context.PushPatterns.SingleAsync(p => p.PushType.Label == pushPatternLabel);
            context.PushNotifications.Add(new Entities.Entities.PushNotification { UserId = userId, PushPatternId = pattern.Id, CreateDate = DateTime.Now, Token1 = token1, Token2 = token2, Token3 = token3, Token4 = token4, Token5 = token5 });
            await context.SaveChangesAsync();
        }
        public Task SendPushGroupAsync(int pageSize = 100) => Task.CompletedTask;
        public Task DeliverAsync(long pushNotificationId) => Task.CompletedTask;
    }
}
