using Application.Common.Enumerable.Code;
using Application.Services.ClinicSrvs.ClinicCatalogSrv;
using Application.Services.ClinicSrvs.ClinicCatalogSrv.Dto;
using Application.Services.ClinicSrvs.ClinicReserveItemSrv;
using Application.Services.ClinicSrvs.ClinicReserveItemSrv.Dto;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Order.RebateSrv;
using Application.Services.TripSrv.TripSrv.Iface;
using Entities.Entities;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using static Application.Tests.Clinic.ClinicReserveTestKit;

namespace Application.Tests.Clinic;

public class ClinicReserveItemTests : IClassFixture<ClinicLocalDbFixture>
{
    private readonly ClinicLocalDbFixture _fixture;

    public ClinicReserveItemTests(ClinicLocalDbFixture fixture) => _fixture = fixture;


    private ClinicReserveItemService NewService(out FakeProxy<ITripService> trip, out FakeProxy<IPushNotificationService> push,
        Persistence.Context.DataBaseContext? sharedContext = null)
    {
        var context = sharedContext ?? _fixture.NewContext();
        var wallet = NewWallet(_fixture, true, context).Wallet;
        trip = FakeProxy<ITripService>.Create().Proxy;
        push = FakeProxy<IPushNotificationService>.Create().Proxy;
        var tripInstance = (ITripService)(object)trip;
        var pushInstance = (IPushNotificationService)(object)push;
        return new ClinicReserveItemService(context, wallet, pushInstance, tripInstance, NullLogger<ClinicReserveItemService>.Instance);
    }

    private async Task<long> AddPackageAsync(World world, string assistanceName, double price, double pre)
    {
        using var context = _fixture.NewContext();
        var assistance = new Assistance { Name = assistanceName, Active = true, IsGrooming = false, ProviderRoleId = await AssistanceTestRoles.IdAsync(context, "Clinic") };
        context.Assistances.Add(assistance);
        await context.SaveChangesAsync();
        var catalog = new ClinicCatalogService(context, _fixture.Mapper, NullLogger<ClinicCatalogService>.Instance);
        var service = (await catalog.AddServiceAsync(new ClinicServiceInputDto { ClinicId = world.ClinicId, AssistanceId = assistance.Id, DurationMinutes = 30 }, null)).Data;
        var package = (await catalog.AddPackageAsync(new ClinicServicePackageInputDto { ClinicServiceId = service.Id, Name = "P-" + assistanceName, Price = price, PrePaymentPrice = pre }, null)).Data;
        await catalog.ApproveServiceAsync(new ClinicServiceApproveDto { Id = service.Id, Approve = true, CommissionPercent = 20 });
        return package.Id;
    }

    /// <summary>رزرو پرداخت‌شده با دو بسته: بسته‌ی اصلی (پیش‌پرداخت ۲۰۰٬۰۰۰) + بسته‌ی دوم (قیمت ۴۰۰٬۰۰۰، پیش‌پرداخت ۱۰۰٬۰۰۰).</summary>
    private async Task<(World World, long ReserveId, long SecondPackage)> PaidReserveAsync()
    {
        var world = await BuildWorldAsync(_fixture);
        var second = await AddPackageAsync(world, "Cut" + Guid.NewGuid().ToString("N")[..6], 400_000, 100_000);
        var input = Input(world, Tomorrow(10));
        input.ExtraPackageIds = new List<long> { second };
        var created = await NewReserveService(_fixture).CreateAsync(input, world.BookerId);
        Assert.True(created.IsSuccess);
        await PayAsync(_fixture, created.Data.Id);
        return (world, created.Data.Id, second);
    }

    private async Task OpenCompletionAsync(long reserveId)
    {
        using var context = _fixture.NewContext();
        await context.ClinicReserves.Where(r => r.Id == reserveId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.DoDate, DateTime.Now.AddMinutes(-1)));
    }

    [Theory]
    [InlineData(VenueRebateScopeEnum.Service, true)]
    [InlineData(VenueRebateScopeEnum.Package, true)]
    [InlineData(VenueRebateScopeEnum.Package, false)]
    public async Task Cancel_DiscountedPackage_RefundsOnlyWhatWasPaidForIt(VenueRebateScopeEnum scope, bool paid)
    {
        if (!_fixture.Available) return;

        var world = await BuildWorldAsync(_fixture);
        var second = await AddPackageAsync(world, "Discounted", 400_000, 100_000);
        using var context = _fixture.NewContext();
        var serviceId = await context.ClinicServicePackages.Where(package => package.Id == second)
            .Select(package => package.ClinicServiceId).SingleAsync();
        var label = RebateTypeLabels.ClinicReserve;
        var rebate = new Rebate
        {
            Name = "Service discount", CodeValue = Guid.NewGuid().ToString("N"),
            Type = await context.Codes.FirstOrDefaultAsync(code => code.Label == label) ?? new Code { Name = label, Label = label },
            TargetType = ClubRewardTargetTypeEnum.Clinic, TargetId = world.ClinicId,
            ScopeType = scope, ScopeId = scope == VenueRebateScopeEnum.Package ? second : serviceId,
            PriceValue = 25, SiteFundedPercent = 0, ProviderFundedPercent = 100,
            Active = true, StartDatetime = DateTime.Today, EndDatetime = DateTime.Today,
            UseCount = 5, MaxUsePerUser = 1
        };
        context.Rebate.Add(rebate);
        await context.SaveChangesAsync();
        var rebates = new RebateService(context, _fixture.Mapper);
        var reservations = NewReserveService(_fixture, rebate: rebates);
        var input = Input(world, Tomorrow(10));
        input.ExtraPackageIds.Add(second);
        var created = await reservations.CreateAsync(input, world.BookerId);
        Assert.True(created.IsSuccess);
        Assert.True((await reservations.SetRebateCodeAsync(created.Data.Id, rebate.CodeValue, world.BookerId)).IsSuccess);
        if (paid)
        {
            await PayAsync(_fixture, created.Data.Id);
            await OpenCompletionAsync(created.Data.Id);
        }

        var cancellation = await NewService(out _, out _).SetStatusAsync(created.Data.Id, second,
            new ClinicReserveItemStatusDto { Status = (int)ClinicReserveItemStatusEnum.Cancelled, Reason = "Package cancelled" },
            world.Seed.OwnerUserId, true);
        Assert.True(cancellation.IsSuccess);
        Assert.Equal(paid ? 75_000 : 0, cancellation.Data.RefundAmount);

        using var verify = _fixture.NewContext();
        var reserve = await verify.ClinicReserves.AsNoTracking().SingleAsync(row => row.Id == created.Data.Id);
        Assert.Equal(200_000, reserve.PaymentPrice);
        Assert.Equal(0, reserve.RebatePrice);
        if (paid)
            Assert.Equal(200_000, reserve.ProviderShare + reserve.SiteShare);
        else
        {
            Assert.Null(reserve.RebateId);
            Assert.False(reserve.ServiceRebateQuoted);
        }
    }

    [Fact]
    public async Task Cancel_OneOfTwo_RefundsItsShare_KeepsReserve_AndRecomputesShares()
    {
        if (!_fixture.Available) return;
        var (world, reserveId, second) = await PaidReserveAsync();
        await OpenCompletionAsync(reserveId);
        var service = NewService(out var trip, out _);

        var result = await service.SetStatusAsync(reserveId, second, new ClinicReserveItemStatusDto { Status = (int)ClinicReserveItemStatusEnum.Cancelled, Reason = "x" }, world.Seed.OwnerUserId, true);
        Assert.True(result.IsSuccess);
        Assert.False(result.Data.ReserveCancelled);
        // پرداخت ۳۰۰٬۰۰۰ = ۲۰۰ + ۱۰۰ → سهم بسته‌ی دوم ۱۰۰٬۰۰۰
        Assert.Equal(100_000, result.Data.RefundAmount);
        Assert.Equal(0, result.Data.Items.Summary.RefundedTotal);

        using var context = _fixture.NewContext();
        var reserve = await context.ClinicReserves.AsNoTracking().Include(r => r.Items).FirstAsync(r => r.Id == reserveId);
        Assert.False(reserve.IsCancel);
        Assert.Equal(200_000, reserve.PaymentPrice);
        Assert.Equal(1_000_000, reserve.Price);
        Assert.Equal(200_000, reserve.OnlineAmount);
        Assert.Equal(reserve.PaymentPrice, reserve.ProviderShare + reserve.SiteShare);
        var cancelled = reserve.Items.Single(i => i.Status == (int)ClinicReserveItemStatusEnum.Cancelled);
        Assert.Equal(0, cancelled.ProviderShare + cancelled.SiteShare);
        Assert.Equal(reserve.PaymentPrice, reserve.Items.Where(i => i.Status != (int)ClinicReserveItemStatusEnum.Cancelled).Sum(i => i.ProviderShare + i.SiteShare));

        var credit = await context.ReservationRefundRequests.AsNoTracking().Where(r => r.SourceKey == "ClinicPackageRefund:" + cancelled.Id).ToListAsync();
        Assert.False(await context.Wallets.AnyAsync(w => w.Name == "ClinicPackageRefund:" + cancelled.Id));
        Assert.Null(cancelled.RefundDate);
        Assert.Single(credit);
        Assert.Equal(100_000, credit[0].Amount);
        Assert.Equal("pending", credit[0].Status);
        Assert.Null(credit[0].WalletId);
        Assert.DoesNotContain("CancelLinkedTripForClinicReserveAsync", trip.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProviderCannotCancelReservationByRemovingFinalPackage(bool duringCompletion)
    {
        if (!_fixture.Available) return;
        var (world, reserveId, second) = await PaidReserveAsync();
        await OpenCompletionAsync(reserveId);
        var cancel = new ClinicReserveItemStatusDto { Status = (int)ClinicReserveItemStatusEnum.Cancelled, Reason = "x" };
        Assert.True((await NewService(out _, out _).SetStatusAsync(reserveId, second, cancel, world.Seed.OwnerUserId, true)).IsSuccess);

        using var context = _fixture.NewContext();
        var service = NewService(out var trip, out _, context);
        await using var tx = duringCompletion ? await context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;
        var result = await service.SetStatusAsync(reserveId, world.PackageId, cancel, world.Seed.OwnerUserId, false, duringCompletion);
        Assert.False(result.IsSuccess);
        Assert.Contains("درخواست لغو", result.Messages.Single().Item1);
        if (tx != null) await tx.CommitAsync();

        var reserve = await context.ClinicReserves.AsNoTracking().Include(r => r.Items).SingleAsync(r => r.Id == reserveId);
        Assert.False(reserve.IsCancel);
        Assert.Equal(200_000, reserve.PaymentPrice);
        var remaining = Assert.Single(reserve.Items.Where(i => i.Status != (int)ClinicReserveItemStatusEnum.Cancelled));
        Assert.False(await context.ReservationRefundRequests.AnyAsync(r => r.SourceKey == "ClinicPackageRefund:" + remaining.Id));
        Assert.DoesNotContain("CancelLinkedTripForClinicReserveAsync", trip.Calls);
    }

    [Fact]
    public async Task Cancel_LastItem_CancelsReserve_RefundsRemainder_AndCancelsLinkedTrip()
    {
        if (!_fixture.Available) return;
        var (world, reserveId, second) = await PaidReserveAsync();
        await OpenCompletionAsync(reserveId);
        var service = NewService(out var trip, out _);
        var cancel = new ClinicReserveItemStatusDto { Status = (int)ClinicReserveItemStatusEnum.Cancelled, Reason = "x" };

        Assert.True((await service.SetStatusAsync(reserveId, second, cancel, world.Seed.OwnerUserId, true)).IsSuccess);
        var last = await service.SetStatusAsync(reserveId, world.PackageId, cancel, world.Seed.OwnerUserId, true);
        Assert.True(last.IsSuccess);
        Assert.True(last.Data.ReserveCancelled);
        Assert.Equal(200_000, last.Data.RefundAmount);
        Assert.Contains("CancelLinkedTripForClinicReserveAsync", trip.Calls);

        using var context = _fixture.NewContext();
        var reserve = await context.ClinicReserves.AsNoTracking().FirstAsync(r => r.Id == reserveId);
        Assert.True(reserve.IsCancel);
        Assert.Equal(0, reserve.PaymentPrice);
        Assert.Equal(0, reserve.ProviderShare + reserve.SiteShare);
        var ledgerNames = (await context.ClinicReserveItems.AsNoTracking().Where(i => i.ClinicReserveId == reserveId).Select(i => i.Id).ToListAsync())
            .Select(id => "ClinicPackageRefund:" + id).ToList();
        Assert.Equal(300_000, await context.ReservationRefundRequests.AsNoTracking().Where(r => ledgerNames.Contains(r.SourceKey)).SumAsync(r => r.Amount));

        Assert.False(await context.Wallets.AnyAsync(w => ledgerNames.Contains(w.Name)));

        // دوباره لغو/تأیید: رد می‌شود
        Assert.False((await service.SetStatusAsync(reserveId, world.PackageId, cancel, world.Seed.OwnerUserId, true)).IsSuccess);
    }

    [Fact]
    public async Task Status_RequiresReasonValidTransitionAndPermission()
    {
        if (!_fixture.Available) return;
        var (world, reserveId, second) = await PaidReserveAsync();
        var service = NewService(out _, out _);

        Assert.False((await service.SetStatusAsync(reserveId, second, new ClinicReserveItemStatusDto { Status = (int)ClinicReserveItemStatusEnum.Cancelled }, world.Seed.OwnerUserId, true)).IsSuccess); // بدون دلیل
        Assert.False((await service.SetStatusAsync(reserveId, second, new ClinicReserveItemStatusDto { Status = 1 }, world.Seed.OwnerUserId, true)).IsSuccess); // هدف نامعتبر
        Assert.False((await service.SetStatusAsync(reserveId, second, new ClinicReserveItemStatusDto { Status = (int)ClinicReserveItemStatusEnum.Approved }, world.Seed.OtherUserId, false)).IsSuccess); // کاربر غریبه
        Assert.False((await service.SetStatusAsync(reserveId, second, new ClinicReserveItemStatusDto { Status = (int)ClinicReserveItemStatusEnum.Approved }, world.BookerId, false)).IsSuccess); // خود مشتری مدیر نیست
        Assert.True((await service.SetStatusAsync(reserveId, second, new ClinicReserveItemStatusDto { Status = (int)ClinicReserveItemStatusEnum.Approved }, world.Seed.OwnerUserId, true)).IsSuccess);
        Assert.False((await service.SetStatusAsync(reserveId, second, new ClinicReserveItemStatusDto { Status = (int)ClinicReserveItemStatusEnum.Approved }, world.Seed.OwnerUserId, true)).IsSuccess); // تأیید دوباره
        // ادمین می‌تواند لغو کند
        Assert.True((await service.SetStatusAsync(reserveId, second, new ClinicReserveItemStatusDto { Status = (int)ClinicReserveItemStatusEnum.Cancelled, Reason = "x" }, 0, true)).IsSuccess);

        // کاربر فقط فهرست رزرو خودش را می‌بیند
        Assert.True((await service.GetForBookerAsync(reserveId, world.BookerId)).IsSuccess);
        Assert.False((await service.GetForBookerAsync(reserveId, world.Seed.OtherUserId)).IsSuccess);
    }

    [Fact]
    public async Task Admin_Add_IsPayAtVenue_AndCanEditUnpaid()
    {
        if (!_fixture.Available) return;
        var (world, reserveId, _) = await PaidReserveAsync();
        var third = await AddPackageAsync(world, "Scan" + Guid.NewGuid().ToString("N")[..6], 150_000, 50_000);
        var service = NewService(out _, out _);

        await OpenCompletionAsync(reserveId);
        service = NewService(out _, out _);

        var added = await service.AddAsync(reserveId, new ClinicReserveItemAddDto { PackageId = third }, world.Seed.OwnerUserId, true);
        Assert.True(added.IsSuccess);
        var item = added.Data.Items.Single(i => i.PackageId == third);
        Assert.True(item.AddedAfterPayment);
        Assert.Equal(0, item.OnlineAmount);

        using (var context = _fixture.NewContext())
        {
            var reserve = await context.ClinicReserves.AsNoTracking().FirstAsync(r => r.Id == reserveId);
            Assert.Equal(1_550_000, reserve.Price);        // ۱٬۰۰۰٬۰۰۰ + ۴۰۰٬۰۰۰ + ۱۵۰٬۰۰۰
            Assert.Equal(300_000, reserve.OnlineAmount);   // آنلاین تغییر نمی‌کند
            Assert.Equal(300_000, reserve.PaymentPrice);
        }

        // همان خدمت دوباره، یا پکیج کلینیک دیگر
        Assert.False((await service.AddAsync(reserveId, new ClinicReserveItemAddDto { PackageId = third }, world.Seed.OtherUserId, false)).IsSuccess);

        // رزرو پرداخت‌نشده
        var unpaid = (await NewReserveService(_fixture).CreateAsync(Input(world, Tomorrow(15)), world.BookerId)).Data;
        Assert.False((await service.AddAsync(unpaid.Id, new ClinicReserveItemAddDto { PackageId = third }, world.Seed.OwnerUserId, false)).IsSuccess);
        Assert.True((await service.AddAsync(unpaid.Id, new ClinicReserveItemAddDto { PackageId = third }, 0, true)).IsSuccess);
        var removed = await service.SetStatusAsync(unpaid.Id, third,
            new ClinicReserveItemStatusDto { Status = (int)ClinicReserveItemStatusEnum.Cancelled, Reason = "اصلاح ادمین" }, 0, true);
        Assert.True(removed.IsSuccess);
        Assert.Equal(0, removed.Data.RefundAmount);
    }

    [Fact]
    public async Task Provider_PackagesAreReadOnly_EvenAfterAppointmentStarts()
    {
        Assert.True(_fixture.Available, "LocalDB required");
        var (world, id, second) = await PaidReserveAsync();
        await OpenCompletionAsync(id);
        var service = NewService(out _, out _);
        Assert.False((await service.GetForManagerAsync(id, world.Seed.OwnerUserId, false)).Data.CanManage);
        Assert.False((await service.SetStatusAsync(id, second,
            new ClinicReserveItemStatusDto { Status = 3, Reason = "حذف خارج تکمیل" }, world.Seed.OwnerUserId, false)).IsSuccess);
        Assert.False((await service.AddAsync(id,
            new ClinicReserveItemAddDto { PackageId = second }, world.Seed.OwnerUserId, false)).IsSuccess);
    }

    [Theory]
    [InlineData(300_000, 200_000, 300_000, false, 200_000)]
    [InlineData(300_000, 100_000, 300_000, false, 100_000)]
    [InlineData(100_000, 100_000, 100_000, true, 100_000)]
    [InlineData(0, 100_000, 300_000, false, 0)]
    [InlineData(300_000, 0, 300_000, false, 0)]
    public void RefundShare_IsProportionalAndNeverExceedsRemaining(double remaining, double weight, double total, bool last, double expected) =>
        Assert.Equal(expected, ClinicReserveItemRules.RefundShare(remaining, weight, total, last));
}
