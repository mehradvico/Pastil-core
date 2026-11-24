using Application.Common.Dto.Result;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.ReserveDebtSrv;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Application.Services.ReserveCompleteSrv;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Microsoft.EntityFrameworkCore;
using Persistence.Context;
using Xunit;
using static Application.Tests.Clinic.ClinicReserveTestKit;

namespace Application.Tests.Clinic;

/// <summary>
/// تکمیل رزرو با مبلغ نهایی/دریافتی در محل/دریافت‌نشده (مشترک بین مربی، کلینیک و آرایشگاه؛ اینجا روی کلینیک).
/// بسته‌ی تست: قیمت ۱٬۰۰۰٬۰۰۰، پیش‌پرداخت آنلاین ۲۰۰٬۰۰۰، کمیسیون ۱۰٪.
/// </summary>
public class ClinicReserveCompleteTests : IClassFixture<ClinicLocalDbFixture>
{
    private readonly ClinicLocalDbFixture _fixture;

    public ClinicReserveCompleteTests(ClinicLocalDbFixture fixture) => _fixture = fixture;

    private async Task<ClinicReserve> LoadAsync(long id)
    {
        using var context = _fixture.NewContext();
        return await context.ClinicReserves.AsNoTracking().FirstAsync(r => r.Id == id);
    }

    // رزرو پرداخت‌شده، تأییدشده و زمانش گذشته (آماده‌ی تکمیل)
    private async Task<(World World, long ReserveId)> ReadyAsync()
    {
        var world = await BuildWorldAsync(_fixture);
        var created = (await NewReserveService(_fixture).CreateAsync(Input(world, Tomorrow(10)), world.BookerId)).Data;
        await PayAsync(_fixture, created.Id);
        Assert.True((await NewApprovalService(_fixture).ApproveAsync(created.Id, world.Seed.OwnerUserId)).IsSuccess);
        using (var context = _fixture.NewContext())
            await context.ClinicReserves.Where(r => r.Id == created.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.DoDate, DateTime.Now.AddHours(-2)).SetProperty(r => r.EndDate, DateTime.Now.AddHours(-1)));
        return (world, created.Id);
    }

    private static ReserveDebtService NewDebtService(DataBaseContext context, double balance)
    {
        var wallet = FakeProxy<IWalletService>.Create((method, args) =>
        {
            if (method.Name == nameof(IWalletService.GetAmountValueAsync))
                return Task.FromResult(balance);
            if (method.Name == nameof(IWalletService.InsertAsyncDto))
            {
                var dto = (WalletDto)args![0]!;
                context.Wallets.Add(new Wallet { Name = dto.Name, Amount = dto.Amount, IsIncrease = dto.IsIncrease, UserId = dto.UserId, ClinicReserveId = dto.ClinicReserveId, CreateDate = DateTime.Now });
                context.SaveChanges();
                return Task.FromResult(new BaseResultDto<WalletDto>(true, dto));
            }
            return null;
        }).Instance;
        return new ReserveDebtService(context, wallet, FakeProxy<IPushNotificationService>.Create().Instance);
    }

    private static string Message(BaseResultDto result) => result.Messages?.FirstOrDefault()?.Item1;

    [Fact]
    public async Task Commission_IsExposedOnlyAfterCompletion_AndBothFinalSharesUseEnteredTotal()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var (world, id) = await ReadyAsync();
        var before = await NewReserveService(_fixture).FindAsync(id, null, world.Seed.OwnerUserId);
        Assert.True(before.IsSuccess);
        Assert.Equal(0, before.Data.SiteShare);
        Assert.Equal(0, before.Data.ProviderShare);
        var completed = await NewReserveService(_fixture).CompleteAsync(id, world.Seed.OwnerUserId,
            new ReserveCompleteDto { FinalAmount = 1200000 });
        Assert.True(completed.IsSuccess);
        Assert.Equal(120000, completed.Data.SiteShare);
        var json = System.Text.Json.JsonSerializer.SerializeToElement(completed.Data);
        Assert.Equal(1080000, json.GetProperty("FinalProviderShare").GetDouble());
        Assert.Equal(80000, completed.Data.ProviderShare); // only the remaining online payout
        var booker = await NewReserveService(_fixture).FindAsync(id, world.BookerId, null);
        var bookerJson = System.Text.Json.JsonSerializer.SerializeToElement(booker.Data);
        Assert.False(booker.Data.CommissionCalculated);
        Assert.Equal(0, bookerJson.GetProperty("FinalProviderShare").GetDouble());
    }

    [Fact]
    public async Task Invoice_RevokedStaffCannotRead_AndOwnerCannotEditAfterCompletion()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var (world, id) = await ReadyAsync();
        using var context = _fixture.NewContext();
        await context.ClinicReserves.Where(r => r.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.AssigneeUserId, (long?)world.Seed.OtherUserId));
        Assert.False((await ReserveInvoiceAccess.CheckAsync(context, "clinic", id, world.Seed.OtherUserId, false, default)).CanRead);
        var staff = new ClinicUser { ClinicId = world.ClinicId, UserId = world.Seed.OtherUserId, Active = true, UserAccept = true };
        context.ClinicUsers.Add(staff); await context.SaveChangesAsync();
        Assert.True((await ReserveInvoiceAccess.CheckAsync(context, "clinic", id, world.Seed.OtherUserId, false, default)).CanEdit);
        staff.Active = false; await context.SaveChangesAsync();
        Assert.False((await ReserveInvoiceAccess.CheckAsync(context, "clinic", id, world.Seed.OtherUserId, false, default)).CanRead);
        Assert.True((await NewReserveService(_fixture).CompleteAsync(id, world.Seed.OwnerUserId)).IsSuccess);
        var owner = await ReserveInvoiceAccess.CheckAsync(context, "clinic", id, world.Seed.OwnerUserId, false, default);
        Assert.True(owner.CanRead);
        Assert.False(owner.CanEdit);
    }

    private Application.Services.ClinicSrvs.ClinicReserveSrv.ClinicReserveService CompletionService(DataBaseContext context)
    {
        var wallet = NewWallet(_fixture, true, context).Wallet;
        var items = new Application.Services.ClinicSrvs.ClinicReserveItemSrv.ClinicReserveItemService(context, wallet,
            FakeProxy<IPushNotificationService>.Create().Instance,
            FakeProxy<Application.Services.TripSrv.TripSrv.Iface.ITripService>.Create().Instance,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Application.Services.ClinicSrvs.ClinicReserveItemSrv.ClinicReserveItemService>.Instance);
        var packages = new ReserveCompletionPackages(context, items, null!);
        return new(context, wallet, NewRebate(), NewPush().Push,
            FakeProxy<Application.Services.Accounting.ScoreTransactionSrv.Iface.IScoreTransactionService>.Create().Instance,
            FakeProxy<Application.Services.PastilClubSrvs.PointEventSrv.Iface.IClubPointIntegrationService>.Create().Instance,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ClinicReserveService>.Instance,
            completionPackages: packages);
    }

    [Theory]
    [InlineData(750000, true)]
    [InlineData(-1, false)]
    public async Task Complete_PackageReplacementAndFinalAmount_AreAtomic(double final, bool succeeds)
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var (world, id) = await ReadyAsync();
        using var context = _fixture.NewContext();
        var extra = new ClinicServicePackage
        {
            ClinicServiceId = world.ServiceId, Name = "پکیج اضافه", Active = true, Price = 300000, PrePaymentPrice = 50000
        };
        context.ClinicServicePackages.Add(extra);
        await context.SaveChangesAsync();
        await context.ClinicServices.Where(s => s.Id == world.ServiceId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.CommissionPercent, 25m));
        var result = await CompletionService(context).CompleteAsync(id, world.Seed.OwnerUserId, new ReserveCompleteDto
        {
            FinalAmount = final,
            PackageChanges = new ReserveCompletionPackageChanges
            {
                AddPackageIds = new[] { extra.Id }, RemovePackageIds = new[] { world.PackageId }, RemovalReason = "خدمت جایگزین"
            }
        });
        Assert.Equal(succeeds, result.IsSuccess);
        using var verify = _fixture.NewContext();
        var reserve = await verify.ClinicReserves.AsNoTracking().Include(r => r.Items).FirstAsync(r => r.Id == id);
        Assert.Equal(succeeds, reserve.DoneDate.HasValue);
        Assert.Equal(succeeds ? 300000 : 1000000, reserve.Price);
        Assert.Equal(succeeds ? final : (double?)null, reserve.FinalAmount);
        if (succeeds) Assert.Equal(187500, reserve.SiteShare);
        Assert.Equal(succeeds, reserve.Items.Any(i => i.ClinicServicePackageId == extra.Id && i.Status != 3));
        Assert.Equal(!succeeds, reserve.Items.Any(i => i.ClinicServicePackageId == world.PackageId && i.Status != 3));
        var refunded = await verify.ReservationRefundRequests.Where(r => r.UserId == world.BookerId && r.SourceKey.StartsWith("ClinicPackageRefund:")).SumAsync(r => (double?)r.Amount) ?? 0;
        Assert.Equal(succeeds ? 200000 : 0, refunded);
        Assert.False(await verify.Wallets.AnyAsync(w => w.UserId == world.BookerId && w.Name.StartsWith("ClinicPackageRefund:")));
    }

    [Fact]
    public async Task Complete_WithoutBody_KeepsOldBehaviour_AndOnlyOnce()
    {
        if (!_fixture.Available) return;
        var (world, id) = await ReadyAsync();

        var result = await NewReserveService(_fixture).CompleteAsync(id, world.Seed.OwnerUserId);

        Assert.True(result.IsSuccess);
        Assert.Equal(1_000_000, result.Data.FinalAmount);
        Assert.Equal(800_000, result.Data.ReceivedAtVenue);
        Assert.False(result.Data.NotReceived);
        Assert.NotNull(result.Data.CompletedAt);
        Assert.Equal((int)ClinicReserveStatusEnum.Complete, result.Data.Status);
        var done = await LoadAsync(id);
        Assert.Equal(0, done.DebtAmount);
        Assert.Equal(world.Seed.OwnerUserId, done.CompletedByUserId);

        var again = await NewReserveService(_fixture).CompleteAsync(id, world.Seed.OwnerUserId, new ReserveCompleteDto { FinalAmount = 5 });
        Assert.False(again.IsSuccess);
        Assert.Equal(Resource.Notification.ClinicReserveAlreadyCompleted, Message(again));
        Assert.Equal(1_000_000, (await LoadAsync(id)).FinalAmount);
    }

    [Fact]
    public async Task Complete_Validation_AndAccess()
    {
        if (!_fixture.Available) return;
        var (world, id) = await ReadyAsync();
        var service = NewReserveService(_fixture);

        Assert.Equal(Resource.Notification.AccessDenied, Message(await service.CompleteAsync(id, world.Seed.OtherUserId)));
        Assert.Equal(Resource.Notification.ReserveCompleteFinalBelowOnline,
            Message(await service.CompleteAsync(id, world.Seed.OwnerUserId, new ReserveCompleteDto { FinalAmount = 100_000 })));
        Assert.Equal(Resource.Notification.ReserveCompleteReceivedInvalid,
            Message(await service.CompleteAsync(id, world.Seed.OwnerUserId, new ReserveCompleteDto { FinalAmount = 500_000, ReceivedAtVenue = 300_001 })));
        Assert.Equal(Resource.Notification.ReserveCompleteDetailTooLong,
            Message(await service.CompleteAsync(id, world.Seed.OwnerUserId, new ReserveCompleteDto { Detail = new string('x', 501) })));
        Assert.Equal((int)ClinicReserveStatusEnum.Paid, (await LoadAsync(id)).Status);

        // پرسنلِ انتخاب‌شده‌ی همین رزرو اجازه دارد
        using (var context = _fixture.NewContext())
            await context.ClinicReserves.Where(r => r.Id == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.AssigneeUserId, (long?)world.Seed.OtherUserId));
        Assert.False((await NewReserveService(_fixture).CompleteAsync(id, world.Seed.OtherUserId)).IsSuccess);
        using (var context = _fixture.NewContext())
        {
            context.ClinicUsers.Add(new ClinicUser { ClinicId = world.ClinicId, UserId = world.Seed.OtherUserId, Active = true, UserAccept = true });
            await context.SaveChangesAsync();
        }
        var byStaff = await NewReserveService(_fixture).CompleteAsync(id, world.Seed.OtherUserId,
            new ReserveCompleteDto { FinalAmount = 200_000, Detail = "  ok  " });
        Assert.True(byStaff.IsSuccess);
        Assert.Equal(200_000, byStaff.Data.FinalAmount);
        Assert.Equal(0, byStaff.Data.ReceivedAtVenue);
        Assert.Equal("ok", byStaff.Data.CompleteDetail);
    }

    [Fact]
    public async Task Complete_NotReceived_BecomesDebt_LocksAfterSevenDays_AndWalletPaymentAddsShares()
    {
        if (!_fixture.Available) return;
        var (world, id) = await ReadyAsync();
        var before = await LoadAsync(id);

        var result = await NewReserveService(_fixture).CompleteAsync(id, world.Seed.OwnerUserId,
            new ReserveCompleteDto { FinalAmount = 1_200_000, ReceivedAtVenue = 500_000, NotReceived = true, Detail = "extra vaccine" });
        Assert.True(result.IsSuccess);
        Assert.True(result.Data.NotReceived);
        Assert.Equal(500_000, result.Data.DebtAmount);
        Assert.Null(result.Data.DebtPaidDate);
        before = await LoadAsync(id);

        using (var context = _fixture.NewContext())
        {
            var debts = await NewDebtService(context, 0).GetMyDebtsAsync(world.BookerId);
            var debt = Assert.Single(debts.Data.Items);
            Assert.Equal((int)ReserveDebtKindEnum.Clinic, debt.Kind);
            Assert.Equal(id, debt.ReserveId);
            Assert.Equal(500_000, debt.Amount);
            Assert.False(debts.Data.Locked);
            Assert.False(await ReserveDebtRules.IsLockedAsync(context, world.BookerId, DateTime.Now));
            Assert.True(await ReserveDebtRules.IsLockedAsync(context, world.BookerId, DateTime.Now.AddDays(8)));
            // کیف پول کافی نیست
            Assert.False((await NewDebtService(context, 100).PayFromWalletAsync(world.BookerId, id, ReserveDebtKindEnum.Clinic)).IsSuccess);
        }

        using (var context = _fixture.NewContext())
            Assert.Equal(1, await NewDebtService(context, 10_000_000).CollectForUserAsync(world.BookerId));

        var paid = await LoadAsync(id);
        Assert.NotNull(paid.DebtPaidDate);
        Assert.True(paid.DebtPaidByWallet);
        // کمیسیون قبلاً روی کل مبلغ نهایی ثبت شده؛ دریافت بدهی نباید دوباره کمیسیون بگیرد.
        Assert.Equal(before.SiteShare, paid.SiteShare, 2);
        Assert.Equal(before.ProviderShare + 500_000, paid.ProviderShare, 2);
        using (var context = _fixture.NewContext())
        {
            Assert.True(await context.Wallets.AnyAsync(w => w.ClinicReserveId == id && !w.IsIncrease && w.Amount == 500_000));
            Assert.Empty((await NewDebtService(context, 0).GetMyDebtsAsync(world.BookerId)).Data.Items);
            // پرداخت دوباره چیزی کم نمی‌کند
            Assert.False((await NewDebtService(context, 10_000_000).PayFromWalletAsync(world.BookerId, id, ReserveDebtKindEnum.Clinic)).IsSuccess);
        }
    }

    [Fact]
    public async Task VenueDebt_ProviderMarkPaid_And_AdminWriteOff()
    {
        if (!_fixture.Available) return;
        var (world, id) = await ReadyAsync();
        Assert.True((await NewReserveService(_fixture).CompleteAsync(id, world.Seed.OwnerUserId,
            new ReserveCompleteDto { NotReceived = true })).IsSuccess);
        Assert.Equal(800_000, (await LoadAsync(id)).DebtAmount);

        using var context = _fixture.NewContext();
        var service = NewDebtService(context, 0);
        Assert.False((await service.MarkPaidByClinicAsync(world.Seed.OtherUserId, id, ReserveDebtKindEnum.Clinic)).IsSuccess);
        // نوع اشتباه (همراه) این رزرو را پیدا نمی‌کند
        Assert.False((await service.WriteOffAsync(id, (ReserveDebtKindEnum)0)).IsSuccess);
        Assert.True((await service.MarkPaidByClinicAsync(world.Seed.OwnerUserId, id, ReserveDebtKindEnum.Clinic)).IsSuccess);
        var closed = await LoadAsync(id);
        Assert.NotNull(closed.DebtPaidDate);
        Assert.False(closed.DebtPaidByWallet);
        Assert.False((await service.WriteOffAsync(id, ReserveDebtKindEnum.Clinic)).IsSuccess);
    }
}
