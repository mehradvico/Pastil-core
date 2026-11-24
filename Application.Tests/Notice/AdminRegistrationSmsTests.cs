using Application.Common.Enumerable;
using Application.Common.Enumerable.Message;
using Application.Services.Setting.SmsSrv;
using Application.Tests.Coach;
using Entities.Entities;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Persistence.Context;
using Xunit;

namespace Application.Tests.Notice;

public class AdminRegistrationSmsTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _db;
    public AdminRegistrationSmsTests(CoachLocalDbFixture db) => _db = db;

    private async Task<DataBaseContext> PrepareAsync(MessageTypeEnum type)
    {
        Assert.True(_db.Available, "LocalDB is required.");
        var context = _db.NewContext();
        await context.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.Locked, true));
        context.Users.AddRange(
            new User { RoleId = (long)RoleEnum.Admin, Mobile = "09121110001" },
            new User { RoleId = (long)RoleEnum.Admin, Mobile = "09121110002" });
        if (!await context.SmsSettings.AnyAsync(s => s.SmsType.Label == type.ToString()))
        {
            context.SmsSettings.Add(new SmsSetting
            {
                SmsNumberId = 1, SmsType = new MessageType { Name = "تست", Label = type.ToString() }
            });
        }
        await context.SaveChangesAsync();
        return context;
    }

    [Theory]
    [InlineData(MessageTypeEnum.AdminNewProductOrder)]
    [InlineData(MessageTypeEnum.AdminNewClinicReserve)]
    [InlineData(MessageTypeEnum.AdminNewPansionReserve)]
    [InlineData(MessageTypeEnum.AdminNewCoachReserve)]
    [InlineData(MessageTypeEnum.AdminNewSchoolReserve)]
    [InlineData(MessageTypeEnum.AdminNewGroomerReserve)]
    [InlineData(MessageTypeEnum.AdminNewPetResanTrip)]
    public async Task Event_IsQueuedOnceForEveryActiveAdmin_WithFullNameVenueAndPublicCode(MessageTypeEnum type)
    {
        using var context = await PrepareAsync(type);
        var code = Guid.NewGuid().ToString("N");
        for (var i = 0; i < 2; i++)
            await AdminRegistrationSms.QueueAsync(context, NullLogger.Instance, type, code, "مهراد رضایی", "مرکز پاستیل");
        var messages = await context.Smses.AsNoTracking().Where(s => s.Token1 == code).ToListAsync();
        Assert.Equal(new[] { "09121110001", "09121110002" }, messages.Select(s => s.Receptor).Order());
        Assert.All(messages, sms =>
        {
            Assert.Equal("مهراد_رضایی", sms.Token2);
            Assert.Equal("مرکز_پاستیل", sms.Token3);
            Assert.False(sms.IsSend);
            Assert.Null(sms.Status);
            Assert.NotNull(sms.SendDate);
        });
    }

    [Fact]
    public async Task Recipients_IncludePanelRoles_ExcludeDisabledUsers_AndDeduplicateNormalizedMobiles()
    {
        using var context = await PrepareAsync(MessageTypeEnum.AdminNewProductOrder);
        // Reserve built-in role IDs before creating a custom panel role in the empty fixture.
        context.Roles.AddRange(Enumerable.Range(1, 5).Select(_ => new Role
        {
            Name = "نقش پایه", Label = "Base" + Guid.NewGuid().ToString("N")
        }));
        await context.SaveChangesAsync();
        var permission = new Permission { Name = "پنل", Area = "Admin", Controller = "Dashboard" };
        var panelRole = new Role { Name = "مدیریت سفارشی", Label = "Panel" + Guid.NewGuid().ToString("N"), Permissions = new List<Permission> { permission } };
        context.Roles.Add(panelRole);
        await context.SaveChangesAsync();
        context.Users.AddRange(
            new User { RoleId = panelRole.Id, Mobile = "09121110003" },
            new User { RoleId = (long)RoleEnum.Admin, Mobile = "+989121110001" },
            new User { RoleId = (long)RoleEnum.Admin, Mobile = "۰۹۱۲۱۱۱۰۰۰۲" },
            new User { RoleId = (long)RoleEnum.Admin, Mobile = "09121110004", Locked = true },
            new User { RoleId = (long)RoleEnum.Admin, Mobile = "09121110005", Deleted = true },
            new User { RoleId = (long)RoleEnum.Customer, Mobile = "09121110006" },
            new User { RoleId = (long)RoleEnum.Admin, Mobile = " " },
            new User { RoleId = (long)RoleEnum.Admin, Mobile = "invalid" });
        await context.SaveChangesAsync();
        var code = Guid.NewGuid().ToString("N");

        await AdminRegistrationSms.QueueAsync(context, NullLogger.Instance, MessageTypeEnum.AdminNewProductOrder, code, "مشتری", "فروشگاه");
        Assert.Equal(new[] { "09121110001", "09121110002", "09121110003" },
            await context.Smses.Where(s => s.Token1 == code).Select(s => s.Receptor).OrderBy(m => m).ToArrayAsync());

        permission.Deleted = true;
        await context.SaveChangesAsync();
        var nextCode = Guid.NewGuid().ToString("N");
        await AdminRegistrationSms.QueueAsync(context, NullLogger.Instance, MessageTypeEnum.AdminNewProductOrder, nextCode, "مشتری", "فروشگاه");
        Assert.Equal(new[] { "09121110001", "09121110002" },
            await context.Smses.Where(s => s.Token1 == nextCode).Select(s => s.Receptor).OrderBy(m => m).ToArrayAsync());
    }

    [Fact]
    public async Task ExistingRecipient_DoesNotPreventQueueingForOtherAdmins()
    {
        using var context = await PrepareAsync(MessageTypeEnum.AdminNewProductOrder);
        var code = Guid.NewGuid().ToString("N");
        var setting = await context.SmsSettings.FirstAsync(s => s.SmsType.Label == nameof(MessageTypeEnum.AdminNewProductOrder));
        context.Smses.Add(new Sms
        {
            SmsTypeId = setting.SmsTypeId, Receptor = "+989121110001", Token1 = code,
            CreateDate = DateTime.Now, IsSend = true, Status = true
        });
        await context.SaveChangesAsync();

        await AdminRegistrationSms.QueueAsync(context, NullLogger.Instance, MessageTypeEnum.AdminNewProductOrder, code, "مشتری", "فروشگاه");

        var messages = await context.Smses.Where(s => s.Token1 == code).ToListAsync();
        Assert.Equal(2, messages.Count);
        Assert.True(Assert.Single(messages, s => s.Receptor == "+989121110001").IsSend);
        Assert.False(Assert.Single(messages, s => s.Receptor == "09121110002").IsSend);
    }

    [Fact]
    public async Task PaymentRollback_DropsQueuedSms()
    {
        using var context = await PrepareAsync(MessageTypeEnum.AdminNewSchoolReserve);
        var code = Guid.NewGuid().ToString("N");
        await using (var transaction = await context.BeginTransactionAsync())
        {
            await AdminRegistrationSms.QueueAsync(context, NullLogger.Instance, MessageTypeEnum.AdminNewSchoolReserve, code, "الف ب", "مدرسه");
            Assert.True(await context.Smses.AnyAsync(s => s.Token1 == code));
            await transaction.RollbackAsync();
        }
        using var verify = _db.NewContext();
        Assert.False(await verify.Smses.AnyAsync(s => s.Token1 == code));
    }

    [Fact]
    public async Task AfterCommit_CanQueueBeforeOuterTransactionIsDisposed()
    {
        using var context = await PrepareAsync(MessageTypeEnum.AdminNewPansionReserve);
        var code = Guid.NewGuid().ToString("N");
        await using var transaction = await context.BeginTransactionAsync();
        await transaction.CommitAsync();
        await AdminRegistrationSms.QueueAsync(context, NullLogger.Instance, MessageTypeEnum.AdminNewPansionReserve, code, "نام کامل", "پانسیون");
        Assert.True(await context.Smses.AnyAsync(s => s.Token1 == code));
    }

    [Fact]
    public async Task SetupScript_IsRepeatable_AndAllSevenTemplatesBeginWithAdminTitle()
    {
        Assert.True(_db.Available, "LocalDB is required.");
        using var context = _db.NewContext();
        var lookup = new SmsNumber { Number = "test", SmsProvider = new SmsProvider { Name = "test", Label = "KavenegarLookup" } };
        context.SmsNumbers.Add(lookup);
        await context.SaveChangesAsync();
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !System.IO.File.Exists(Path.Combine(root.FullName, "Pastil.sln"))) root = root.Parent;
        var sql = await System.IO.File.ReadAllTextAsync(Path.Combine(root!.FullName, "scripts", "SeedAdminRegistrationSms.sql"));
        await context.Database.ExecuteSqlRawAsync(sql);
        await context.Database.ExecuteSqlRawAsync(sql);
        var labels = AdminRegistrationSms.Labels;
        var types = await context.MessageTypes.Where(t => labels.Contains(t.Label)).ToListAsync();
        Assert.Equal(7, types.Count);
        foreach (var type in types)
        {
            Assert.StartsWith("ادمین پاستیل\n", type.Body);
            Assert.Contains("%token2", type.Body);
            Assert.Contains("%token3", type.Body);
            var setting = Assert.Single(await context.SmsSettings.AsNoTracking().Where(s => s.SmsTypeId == type.Id).ToListAsync());
            Assert.Equal(lookup.Id, setting.SmsNumberId);
        }
    }

    [Fact]
    public async Task ConcurrentCallbacks_QueueOnlyOneSmsPerAdmin()
    {
        using var setup = await PrepareAsync(MessageTypeEnum.AdminNewProductOrder);
        var code = Guid.NewGuid().ToString("N");
        async Task QueueAsync()
        {
            using var context = _db.NewContext();
            await AdminRegistrationSms.QueueAsync(context, NullLogger.Instance, MessageTypeEnum.AdminNewProductOrder, code, "الف ب", "فروشگاه");
        }
        await Task.WhenAll(QueueAsync(), QueueAsync());
        Assert.Equal(new[] { "09121110001", "09121110002" },
            await setup.Smses.Where(s => s.Token1 == code).Select(s => s.Receptor).OrderBy(m => m).ToArrayAsync());
    }

    [Fact]
    public async Task BundledTrip_WaitsForPayment_AndKeepsPassengerFullNameAndCenter()
    {
        using var context = await PrepareAsync(MessageTypeEnum.AdminNewPetResanTrip);
        var seed = _db.Seed();
        var clinic = new Entities.Entities.ClinicField.Clinic { Name = "کلینیک تست", OwnerId = seed.OwnerUserId, CityId = seed.CityId, CreateDate = DateTime.Now };
        var reserve = new Entities.Entities.ClinicField.ClinicReserve { Clinic = clinic, BookerId = seed.OtherUserId, CreateDate = DateTime.Now, DoDate = DateTime.Now.AddDays(2), EndDate = DateTime.Now.AddDays(2).AddHours(1) };
        var trip = new Trip { UserId = seed.OtherUserId, ClinicReserve = reserve, PaidWithReserve = true, CreateDate = DateTime.Now };
        context.Trips.Add(trip);
        await context.SaveChangesAsync();
        await AdminRegistrationSms.QueueTripAsync(context, NullLogger.Instance, trip.Id);
        Assert.False(await context.Smses.AnyAsync(s => s.Token1 == trip.Id.ToString()));
        await context.Trips.Where(t => t.Id == trip.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.IsPaid, true));
        await AdminRegistrationSms.QueueTripAsync(context, NullLogger.Instance, trip.Id);
        var messages = await context.Smses.Where(s => s.Token1 == trip.Id.ToString()).ToListAsync();
        Assert.Equal(2, messages.Count);
        Assert.All(messages, sms =>
        {
            Assert.Equal("Other_Two", sms.Token2);
            Assert.Equal("کلینیک_تست", sms.Token3);
        });
    }
}
