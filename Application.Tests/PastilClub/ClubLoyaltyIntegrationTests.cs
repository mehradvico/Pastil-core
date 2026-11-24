using Application.Services.PastilClubSrvs.LoyaltySrv;
using Application.Services.PastilClubSrvs.PointEventSrv;
using Application.Services.PastilClubSrvs.PointEventSrv.Dto;
using Application.Services.PastilClubSrvs.PointSrv;
using Application.Tests.Coach;
using Entities.Entities;
using Entities.Entities.PastilClubField;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Persistence.Context;
using Xunit;
using Xunit.Abstractions;

namespace Application.Tests.PastilClub;

public class ClubLoyaltyIntegrationTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _db;
    public ClubLoyaltyIntegrationTests(CoachLocalDbFixture db, ITestOutputHelper output)
    { _db = db; output.WriteLine($"LocalDB available: {db.Available}"); }

    private (ClubLoyaltyService Loyalty, ClubPointService Points, ClubPointEventService Events) Services(DataBaseContext context)
    {
        context.ClubLoyaltySettings.ExecuteDelete();
        context.ClubLoyaltySettings.Add(new ClubLoyaltySettings { UpdatedAtUtc = DateTime.UtcNow });
        context.SaveChanges();
        var loyalty = new ClubLoyaltyService(context);
        var points = new ClubPointService(context, loyalty);
        return (loyalty, points, new ClubPointEventService(context, points, loyalty, new ClubReferralPointService(context, points)));
    }

    private static ClubPointEventDto Completed(long user, string key, ClubPointSourceTypeEnum source = ClubPointSourceTypeEnum.ClinicReservation) =>
        new() { UserId = user, SourceType = source, SourceKey = key, EventType = ClubPendingPointJob.EventType(source), Description = "test" };

    [Fact]
    public async Task Tier_UsesRecentCompletions_AndPaymentRateIsFrozen()
    {
        if (!_db.Available) return;
        var user = _db.Seed().OwnerUserId;
        using var context = _db.NewContext();
        var services = Services(context);
        for (var i = 0; i < 3; i++)
        {
            var key = Guid.NewGuid().ToString();
            await services.Loyalty.CapturePaymentAsync(user, ClubPointSourceTypeEnum.ClinicReservation, key, 200000, 20000, 0, 200000);
            await context.SaveChangesAsync();
            Assert.True((await services.Events.AwardAsync(Completed(user, key))).IsSuccess);
        }
        Assert.Equal("SILVER", (await services.Loyalty.TierAsync(user)).Tier);
        var fourth = Guid.NewGuid().ToString();
        await services.Loyalty.CapturePaymentAsync(user, ClubPointSourceTypeEnum.ClinicReservation, fourth, 200000, 20000, 0, 200000);
        await context.SaveChangesAsync();
        var settings = await context.ClubLoyaltySettings.AsTracking().SingleAsync();
        settings.SilverRateBps = 900;
        await context.SaveChangesAsync();
        var earned = await services.Events.AwardAsync(Completed(user, fourth));
        Assert.Equal(26, earned.Data.Amount);
        Assert.Equal(86, (await services.Points.GetBalanceAsync(user)).Data.AvailablePoint);
        await context.ClubOrderPointSnapshots.Where(s => s.UserId == user)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.CompletedAtUtc, DateTime.UtcNow.AddDays(-91)));
        Assert.Equal("BRONZE", (await services.Loyalty.TierAsync(user)).Tier);
    }

    [Fact]
    public async Task ProductPoints_WaitForReturnWindow_AndAreIdempotent()
    {
        if (!_db.Available) return;
        var user = _db.Seed().OwnerUserId;
        using var context = _db.NewContext();
        var services = Services(context);
        var key = Guid.NewGuid().ToString();
        await services.Loyalty.CapturePaymentAsync(user, ClubPointSourceTypeEnum.ProductOrder, key, 2000000, 200000, 0, 2000000);
        await context.SaveChangesAsync();
        var dto = Completed(user, key, ClubPointSourceTypeEnum.ProductOrder);
        Assert.True((await services.Events.AwardAsync(dto)).IsSuccess);
        var balance = (await services.Points.GetBalanceAsync(user)).Data;
        Assert.Equal(0, balance.AvailablePoint);
        Assert.Equal(200, balance.PendingPoint);
        var snapshot = await context.ClubOrderPointSnapshots.AsTracking().SingleAsync(s => s.Id == ClubLoyaltyService.Key(dto.SourceType,key));
        Assert.Equal(3, (snapshot.AvailableAtUtc!.Value - snapshot.CompletedAtUtc!.Value).TotalDays);
        snapshot.AvailableAtUtc = DateTime.UtcNow.AddMinutes(-1);
        await context.SaveChangesAsync();
        Assert.True((await services.Events.AwardAsync(dto)).IsSuccess);
        Assert.True((await services.Events.AwardAsync(dto)).IsSuccess);
        balance = (await services.Points.GetBalanceAsync(user)).Data;
        Assert.Equal(200, balance.AvailablePoint);
        Assert.Equal(0, balance.PendingPoint);
        Assert.Equal(1, await context.ClubPointTransactions.CountAsync(t => t.UserId == user));
    }

    [Theory]
    [InlineData(3000000,400)]
    [InlineData(10000000,1000)]
    [InlineData(400000,0)]
    public async Task Referral_AwardsOnFirstPaidCompletion_AndReversesWithOrder(long paid, long expected)
    {
        if (!_db.Available) return;
        var seed = _db.Seed();
        using var context = _db.NewContext();
        var services = Services(context);
        var user = await context.Users.AsTracking().SingleAsync(u => u.Id == seed.OwnerUserId);
        user.ReferredByUserId = seed.OtherUserId;
        var rule = await context.ClubPointRules.AsTracking().SingleOrDefaultAsync(r => r.EventType == ClubPointEventTypeEnum.UserReferralReferrer);
        if (rule == null)
        {
            rule = new ClubPointRule { Name = "referral", EventType = ClubPointEventTypeEnum.UserReferralReferrer, CreateDate = DateTime.UtcNow };
            context.ClubPointRules.Add(rule);
        }
        rule.PointAmount = 1000; rule.DailyLimit = 5; rule.MonthlyLimit = 20; rule.Active = true;
        await context.SaveChangesAsync();
        var key = Guid.NewGuid().ToString();
        await services.Loyalty.CapturePaymentAsync(user.Id, ClubPointSourceTypeEnum.ClinicReservation, key, paid, paid / 10, 0, paid);
        await context.SaveChangesAsync();
        var dto = Completed(user.Id, key);
        Assert.True((await services.Events.AwardAsync(dto)).IsSuccess);
        Assert.Equal(expected, (await services.Points.GetBalanceAsync(seed.OtherUserId)).Data.AvailablePoint);
        if (expected == 0)
        {
            var second = Guid.NewGuid().ToString();
            await services.Loyalty.CapturePaymentAsync(user.Id, ClubPointSourceTypeEnum.ClinicReservation, second, 3000000, 300000, 0, 3000000);
            await context.SaveChangesAsync();
            await services.Events.AwardAsync(Completed(user.Id, second));
            Assert.Equal(0, (await services.Points.GetBalanceAsync(seed.OtherUserId)).Data.AvailablePoint);
        }
        Assert.True((await services.Events.ReverseAsync(dto)).IsSuccess);
        Assert.Equal(0, (await services.Points.GetBalanceAsync(seed.OtherUserId)).Data.AvailablePoint);
        Assert.Equal(expected == 0 ? 1 : 0, (await services.Loyalty.TierAsync(user.Id)).CompletedOrders);
    }

    [Fact]
    public async Task ReducingProductItems_UsesPaymentCommissionAndTierSnapshot()
    {
        if (!_db.Available) return;
        var user = _db.Seed().OwnerUserId;
        using var context = _db.NewContext();
        var services = Services(context);
        var item = new ProductOrderItem { Id = 1, BasePrice = 500000, Price = 500000, Count = 2 };
        var store = new Store { CommissionPercent = 10 };
        var order = new ProductOrder { Id = Guid.NewGuid().ToString(), UserId = user, Price = 1000000,
            ProductOrderStores = new List<ProductOrderStore> { new() { Store = store, ProductOrderItems = new List<ProductOrderItem> { item } } } };
        await services.Loyalty.CapturePaymentAsync(user, ClubPointSourceTypeEnum.ProductOrder, order.Id, 1000000, 100000, 0, 1000000,
            commissionSnapshotJson: ClubPaymentAmounts.ProductCommissionSnapshot(order));
        await context.SaveChangesAsync();
        store.CommissionPercent = 90;
        item.Count = 1;
        order.Price = 500000;
        await services.Loyalty.ReduceProductOrderAsync(order);
        await context.SaveChangesAsync();
        var snapshot = await context.ClubOrderPointSnapshots.SingleAsync(s => s.UserId == user);
        Assert.Equal(50000, snapshot.Commission);
        Assert.Equal(20000, snapshot.Cap);
        Assert.Equal(50, snapshot.PointsToEarn);
    }

    [Fact]
    public void Migration_CreatesUsableSchema_AndSeedIsRepeatable()
    {
        if (!_db.Available) return;
        var seed = _db.Seed();
        using var context = _db.NewContext();
        var legacyId = Guid.NewGuid().ToString();
        context.ProductOrders.Add(new ProductOrder { Id = legacyId, UserId = seed.OwnerUserId, IsPaid = true,
            Price = 1000000, BasePrice = 1000000, CreateDate = DateTime.Now, OrderCode = "LEGACY-CLUB-TEST" });
        var oldRule = context.ClubPointRules.AsTracking().SingleOrDefault(r => r.EventType == ClubPointEventTypeEnum.ProductOrderCompleted);
        if (oldRule == null)
        {
            oldRule = new ClubPointRule { Name = "legacy product rule", EventType = ClubPointEventTypeEnum.ProductOrderCompleted, CreateDate = DateTime.UtcNow };
            context.ClubPointRules.Add(oldRule);
        }
        oldRule.PointAmount = 75; oldRule.Active = true;
        var permissionGroup = new Permission { Name = "club test group", Label = "PastilClubManagement", Area = "", Controller = "", Action = "", IsMenu = true };
        var ruleGet = new Permission { Name = "read rules", Label = "PastilClubPointRule", Area = "Admin", Controller = "PastilClubPointRule", Action = "Get", Parent = permissionGroup };
        var rulePut = new Permission { Name = "write rules", Label = "PastilClubPointRule", Area = "Admin", Controller = "PastilClubPointRule", Action = "Put", Parent = ruleGet };
        var readerRole = new Role { Name = "Club reader", Label = "ClubReader" + Guid.NewGuid().ToString("N"), Permissions = new List<Permission> { ruleGet } };
        var writerRole = new Role { Name = "Club writer", Label = "ClubWriter" + Guid.NewGuid().ToString("N"), Permissions = new List<Permission> { ruleGet, rulePut } };
        context.Roles.AddRange(readerRole, writerRole);
        context.SaveChanges();
        context.Database.ExecuteSqlRaw("DROP TABLE ClubOrderPointSnapshots; DROP TABLE ClubLoyaltySettings;");
        // This historical migration predates retirement; supply its empty legacy input
        // only inside the disposable test DB, without restoring a runtime entity.
        context.Database.ExecuteSqlRaw("""
            CREATE TABLE dbo.CompanionReserves (
                Id bigint NOT NULL PRIMARY KEY, BookerId bigint NOT NULL,
                PrePaymentPrice float NOT NULL, RebatePrice float NOT NULL, PaymentPrice float NOT NULL,
                CreateDate datetime2 NOT NULL, DoneDate datetime2 NULL,
                IsReserved bit NOT NULL, IsCancel bit NOT NULL, OperatorStateId bigint NOT NULL
            );
            """);
        var migration = new Persistence.Migrations.ClubLoyaltyPolicy();
        foreach (var operation in migration.UpOperations.Cast<SqlOperation>()) context.Database.ExecuteSqlRaw(operation.Sql);
        var catalog = migration.UpOperations.Cast<SqlOperation>().Last().Sql;
        context.Database.ExecuteSqlRaw(catalog);
        context.Database.ExecuteSqlRaw(migration.UpOperations.Cast<SqlOperation>().First().Sql);
        Assert.Equal(1, context.ClubLoyaltySettings.Single().Version);
        Assert.Equal(5, context.ClubRewardTemplates.Count(t => t.Active && t.IsAutomationAllowed));
        Assert.Equal(700, context.ClubRewardTemplates.Single(t => t.Name == "club-global-wallet-credit-100000").PointCost);
        Assert.Equal(5, context.ClubPointRules.Single(r => r.EventType == ClubPointEventTypeEnum.MemoryCreated).PointAmount);
        var legacy = context.ClubOrderPointSnapshots.Single(s => s.Id == $"1:{legacyId}");
        Assert.Equal(75, legacy.PointsToEarn);
        Assert.Equal(0, legacy.SettingsVersion);
        Assert.Null(legacy.CompletedAtUtc);
        Assert.Equal(0, context.ClubRewardTemplates.Count(t => t.PointCost == 0 && (t.IsAutomationAllowed || t.IsManualAllowed)));
        var settingsGet = context.Permissions.AsNoTracking().Include(p => p.Roles).Single(p => p.Controller == "PastilClubSettings" && p.Action == "Get");
        var settingsPut = context.Permissions.AsNoTracking().Include(p => p.Roles).Single(p => p.Controller == "PastilClubSettings" && p.Action == "Put");
        Assert.True(settingsGet.IsMenu);
        Assert.Equal(permissionGroup.Id, settingsGet.ParentId);
        Assert.Equal(2, settingsGet.Roles.Count);
        Assert.Equal(writerRole.Id, Assert.Single(settingsPut.Roles).Id);
    }
}
