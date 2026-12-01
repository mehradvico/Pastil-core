using Application.Services.ReserveCompleteSrv;
using Application.Services.ReservePackageSrv;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Application.Tests.Coach.CoachReserveTestKit;

namespace Application.Tests.Coach;

public class CoachCompletionPackagesTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _fixture;
    public CoachCompletionPackagesTests(CoachLocalDbFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task CompletionQueuesBookerReceiptAndConfirmationOnceWithoutReminderSettings()
    {
        var world = await BuildWorldAsync(_fixture);
        var created = (await NewReserveService(_fixture).CreateAsync(Input(world, Tomorrow(10)), world.BookerId)).Data;
        await PayAsync(_fixture, created.Id);
        Assert.True((await NewApprovalService(_fixture).ApproveAsync(created.Id, world.Seed.OwnerUserId)).IsSuccess);
        using var db = _fixture.NewContext();
        db.SmsSettings.Add(new Entities.Entities.SmsSetting
        {
            SmsNumberId = 1, SmsType = new Entities.Entities.MessageType { Name = "receipt", Label = "CoachReserveFinalAmount" }
        });
        db.PushPatterns.Add(new Entities.Entities.PushPattern
        {
            PushType = new Entities.Entities.PushType { Name = "receipt", Label = "PushCoachReserveFinalAmount" },
            Title = "receipt", Body = "{0} {1}", Url = "{4}", IsActive = true
        });
        await db.SaveChangesAsync();
        await db.CoachReserves.Where(r => r.Id == created.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.DoDate, DateTime.Now.AddHours(-2)));
        var service = NewReserveService(_fixture);
        var dto = new ReserveCompleteDto { FinalAmount = 10500000 };
        Assert.True((await service.CompleteAsync(created.Id, world.Seed.OwnerUserId, dto)).IsSuccess);
        Assert.False((await service.CompleteAsync(created.Id, world.Seed.OwnerUserId, dto)).IsSuccess);

        var sms = await db.Smses.SingleAsync(s => s.Token1 == created.ReserveCode);
        var push = await db.PushNotifications.SingleAsync(p => p.Token1 == created.ReserveCode);
        var bookerMobile = await db.Users.Where(u => u.Id == world.BookerId).Select(u => u.Mobile).SingleAsync();
        Assert.Equal(bookerMobile, sms.Receptor);
        Assert.Equal(world.BookerId, push.UserId);
        Assert.Equal("10,500,000", sms.Token2);
        Assert.Equal(sms.Token2, push.Token2);
        Assert.Equal($"/coach/reserve-center-{created.Id}", push.Token5);
        Assert.Equal("https://app.pastil.pet" + push.Token5, sms.Token5);
        Assert.True(await Application.Services.ReservationAutomationSrv.ReservationAutomationGuard.AllowAsync(db, smsId: sms.Id));
        Assert.True(await Application.Services.ReservationAutomationSrv.ReservationAutomationGuard.AllowAsync(db, pushId: push.Id));
    }

    [Theory]
    [InlineData(750000, true, false)]
    [InlineData(750000, true, true)]
    [InlineData(-1, false, false)]
    [InlineData(-1, false, true)]
    public async Task Provider_ReadOnly_AndCompletionCommitsPackageEditsAtomically(double final, bool succeeds, bool replace)
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var world = await BuildWorldAsync(_fixture);
        var created = (await NewReserveService(_fixture).CreateAsync(Input(world, Tomorrow(10)), world.BookerId)).Data;
        await PayAsync(_fixture, created.Id);
        Assert.True((await NewApprovalService(_fixture).ApproveAsync(created.Id, world.Seed.OwnerUserId)).IsSuccess);
        using var context = _fixture.NewContext();
        await context.CoachReserves.Where(r => r.Id == created.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.DoDate, DateTime.Now.AddHours(-2)));
        var package = new Entities.Entities.CoachField.CoachServicePackage
        {
            CoachServiceId = world.ServiceId, Name = "extra", Price = 300000, PrePaymentPrice = 50000, Active = true
        };
        context.CoachServicePackages.Add(package);
        await context.SaveChangesAsync();
        var wallet = NewWallet(_fixture, true, context).Wallet;
        var edits = new VenueReservePackageService(context, wallet, NullLogger<VenueReservePackageService>.Instance);
        var view = await edits.GetAsync("coach", created.Id, world.Seed.OwnerUserId, false);
        Assert.True(view.IsSuccess);
        Assert.False(view.Data.CanEdit);
        Assert.False((await edits.AddAsync("coach", created.Id,
            new VenueReservePackageChangeDto { PackageId = package.Id }, world.Seed.OwnerUserId, false)).IsSuccess);
        var completionPackages = new ReserveCompletionPackages(context, null!, edits);
        var service = new Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveService(context, wallet,
            NewRebate(), NewPush().Push,
            FakeProxy<Application.Services.Accounting.ScoreTransactionSrv.Iface.IScoreTransactionService>.Create().Instance,
            FakeProxy<Application.Services.PastilClubSrvs.PointEventSrv.Iface.IClubPointIntegrationService>.Create().Instance,
            NullLogger<Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveService>.Instance,
            NewAutomation(context),
            completionPackages: completionPackages);
        var result = await service.CompleteAsync(created.Id, world.Seed.OwnerUserId, new ReserveCompleteDto
        {
            FinalAmount = final,
            PackageChanges = new ReserveCompletionPackageChanges { AddPackageIds = new[] { package.Id },
                RemovePackageIds = replace ? new[] { world.PackageId } : Array.Empty<long>(), RemovalReason = "replacement" }
        });
        Assert.Equal(succeeds, result.IsSuccess);
        if (succeeds)
        {
            var finalShares = System.Text.Json.JsonSerializer.SerializeToElement(result.Data);
            Assert.True(finalShares.GetProperty("CommissionCalculated").GetBoolean());
            Assert.Equal(final, finalShares.GetProperty("FinalProviderShare").GetDouble() + result.Data.SiteShare);
            Assert.Equal(result.Data.ProviderShare, finalShares.GetProperty("SettlementBalance").GetDouble());
        }

        using var verify = _fixture.NewContext();
        var reserve = await verify.CoachReserves.AsNoTracking().Include(r => r.Items).FirstAsync(r => r.Id == created.Id);
        Assert.Equal(succeeds, reserve.DoneDate.HasValue);
        Assert.Equal(succeeds && !replace ? 2 : 1, reserve.Items.Count);
        Assert.Equal(succeeds ? final : (double?)null, reserve.FinalAmount);
        Assert.Equal(succeeds && replace ? 0 : 200000, reserve.OnlineAmount);
        var refunded = await verify.ReservationRefundRequests.Where(r => r.SourceKey.StartsWith("VenuePackageRefund:") && r.UserId == world.BookerId).SumAsync(r => (double?)r.Amount) ?? 0;
        Assert.Equal(succeeds && replace ? 200000 : 0, refunded);
        Assert.False(await verify.Wallets.AnyAsync(w => w.Name.StartsWith("VenuePackageRefund:") && w.UserId == world.BookerId));
    }
}
