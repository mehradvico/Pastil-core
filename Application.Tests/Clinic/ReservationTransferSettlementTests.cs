using Application.Common.PostCommit;
using Application.Services.Order.PaymentSrv;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.ProductSrvs.WalletSrv;
using Application.Services.ReservationReviewSrv;
using Application.Services.ReservationTransferSrv;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Entities.Entities.PansionField;
using Entities.Entities.SchoolField;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Persistence.Context;
using System.Data;
using Xunit;
using static Application.Tests.Clinic.ClinicReserveTestKit;

namespace Application.Tests.Clinic;

public class ReservationTransferSettlementTests(ClinicLocalDbFixture fixture) : IClassFixture<ClinicLocalDbFixture>
{
    [Theory]
    [InlineData(800_000, 200_000, 0)]
    [InlineData(400_000, 0, 200_000)]
    public async Task DestinationDepositIsComparedWithTheOriginalCustomerPayment(double deposit, double shortfall, double refund)
    {
        Assert.True(fixture.Available, "LocalDB required");
        using var db = fixture.NewContext();
        var id = Random.Shared.NextInt64(1_000_000, long.MaxValue);
        var quote = await new TransferSettlementService(db).QuoteAsync("groomer", id, 600_000, deposit, default);
        Assert.Equal(new TransferFinanceQuote(600_000, shortfall, refund, false), quote);
    }

    [Theory]
    [InlineData(false, 600_000, 200_000)]
    [InlineData(true, 400_000, 400_000)]
    public async Task RepeatedTransferReusesPendingSurplusButCannotReuseAnApprovedWalletCredit(bool approved, double paid, double due)
    {
        Assert.True(fixture.Available, "LocalDB required");
        using var db = fixture.NewContext();
        var seed = fixture.Seed();
        var id = Random.Shared.NextInt64(1_000_000, long.MaxValue);
        var finance = new TransferSettlementService(db);
        var first = await RecordAsync(db, "groomer", id, seed.OtherUserId, 600_000, 1_600_000, 400_000);
        var refund = await db.ReservationRefundRequests.AsNoTracking().SingleAsync(r => r.SourceKey == $"TransferSurplus:{first}");
        if (approved)
            Assert.True((await new ReservationRefundService(db).DecideAsync(refund.Id, seed.OwnerUserId, true, null)).IsSuccess);
        // This separate failed charge never funded the booking. Its compensating refund must not lower the booking balance.
        await new ReservationRefundService(db).QueueAsync("groomer", id, seed.OtherUserId, 25_000, $"PaymentRefund:{id}", "unapplied");
        Assert.Equal(new TransferFinanceQuote(paid, due, 0, false), await finance.QuoteAsync("groomer", id, 400_000, 800_000, default));
        await RecordAsync(db, "groomer", id, seed.OtherUserId, 400_000, 1_600_000, 800_000);
        Assert.Equal(approved ? "approved" : "withdrawn", await db.ReservationRefundRequests.Where(r => r.Id == refund.Id).Select(r => r.Status).SingleAsync());
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable);
        Assert.Equal(paid, await finance.CancellationBaseAsync("groomer", id, 800_000, true));
    }

    [Fact]
    public async Task ArrivalTimeOwnerPendingGatewayAndDisplayedAmountProtectCashCollection()
    {
        Assert.True(fixture.Available, "LocalDB required");
        var world = await BuildWorldAsync(fixture);
        using var db = fixture.NewContext();
        var reserve = new ClinicReserve { BookerId = world.BookerId, ClinicId = world.ClinicId, ClinicServiceId = world.ServiceId,
            ClinicServicePackageId = world.PackageId, UserPetId = world.UserPetId, ReserveCode = Guid.NewGuid().ToString("N"),
            IsReserved = true, OwnerDecision = (int)ClinicReserveOwnerDecisionEnum.Pending,
            Mode = (int)ClinicServiceModeEnum.InPerson, DoDate = Tomorrow(10), EndDate = Tomorrow(11),
            Price = 1_600_000, PaymentPrice = 800_000, OnlineAmount = 800_000, CreateDate = DateTime.Now };
        db.ClinicReserves.Add(reserve);
        await db.SaveChangesAsync();
        var transfer = await RecordAsync(db, "clinic", reserve.Id, world.BookerId, 600_000, reserve.Price, reserve.PaymentPrice);
        var finance = new TransferSettlementService(db);
        var owner = world.Seed.OwnerUserId;
        var input = new TransferCollectionInput(transfer, 200_000);
        var view = (await finance.ReadAsync("clinic", reserve.Id, world.BookerId, SettlementAudience.Booker, default)).Data;
        Assert.Equal(800_000d, view.PayAtVenue);
        Assert.True(view.CanPay);
        reserve.OwnerDecision = (int)ClinicReserveOwnerDecisionEnum.Approved;
        await db.SaveChangesAsync();
        Assert.False((await finance.CollectAsync("clinic", reserve.Id, owner, owner, input, default)).IsSuccess);
        reserve.OwnerDecision = (int)ClinicReserveOwnerDecisionEnum.Pending;
        reserve.DoDate = DateTime.Now.AddMinutes(-10);
        await db.SaveChangesAsync();
        Assert.False((await finance.ReadAsync("clinic", reserve.Id, owner, SettlementAudience.Provider, default)).Data.CanCollect);
        Assert.False((await finance.CollectAsync("clinic", reserve.Id, owner, owner, input, default)).IsSuccess);
        reserve.OwnerDecision = (int)ClinicReserveOwnerDecisionEnum.Approved;
        await db.SaveChangesAsync();
        Assert.True((await finance.ReadAsync("clinic", reserve.Id, owner, SettlementAudience.Provider, default)).Data.CanCollect);
        Assert.False((await finance.CollectAsync("clinic", reserve.Id, world.BookerId, world.BookerId, input, default)).IsSuccess);
        var target = $"clinic:{reserve.Id}:{transfer}";
        var attempt = new Entities.Entities.Payment { UserId = world.BookerId, Amount = 200_000, GrossAmount = 200_000,
            CallBackTypeLabel = TransferSettlementService.CallbackLabel, CallBackId = target, IsOnline = true, CreateDate = DateTime.Now };
        db.Payments.Add(attempt);
        await db.SaveChangesAsync();
        Assert.False((await finance.CollectAsync("clinic", reserve.Id, owner, owner, input, default)).IsSuccess);
        // Even after gateway expiry, a confirmation of unknown outcome must prevent a second payment.
        attempt.GatewayStatus = PaymentAttemptRules.TransferBankPending;
        attempt.CreateDate = DateTime.Now.AddHours(-2);
        await db.SaveChangesAsync();
        Assert.False((await finance.CollectAsync("clinic", reserve.Id, owner, owner, input, default)).IsSuccess);
        attempt.IsSuccess = false;
        attempt.GatewayStatus = "FAILED";
        await db.SaveChangesAsync();
        Assert.False((await finance.CollectAsync("clinic", reserve.Id, owner, owner, input with { Amount = 50_000 }, default)).IsSuccess);
        Assert.False((await finance.CollectAsync("clinic", reserve.Id, owner, owner, input with { TransferId = transfer + 1 }, default)).IsSuccess);
        Assert.True((await finance.CollectAsync("clinic", reserve.Id, owner, owner, input, default)).IsSuccess);
        Assert.True((await finance.CollectAsync("clinic", reserve.Id, owner, owner, input, default)).IsSuccess);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable);
        Assert.False((await finance.VerifyAsync(target, world.BookerId, 200_000, false, attempt.Id)).IsSuccess);
        Assert.Equal(800_000d, await finance.CancellationBaseAsync("clinic", reserve.Id, reserve.PaymentPrice, true));
        var receipt = await db.Set<ReservationTransferSettlement>().AsNoTracking().SingleAsync(r => r.TransferId == transfer);
        Assert.Equal(world.Seed.ProviderId, receipt.CashProviderId);
        Assert.Null(receipt.PaymentId);
    }

    [Theory]
    [InlineData(800_000, 0, 600_000)]
    [InlineData(800_000, 200_000, 800_000)]
    [InlineData(400_000, 0, 600_000)]
    public async Task DestinationAcceptanceExpiryRefundsNetReceiptsOnce(double required, double topUp, double expectedRefund)
    {
        Assert.True(fixture.Available, "LocalDB required");
        var world = await BuildWorldAsync(fixture);
        using var db = fixture.NewContext();
        var reserve = new ClinicReserve { ClinicId = world.ClinicId, ClinicServiceId = world.ServiceId,
            ClinicServicePackageId = world.PackageId, UserPetId = world.UserPetId, BookerId = world.BookerId,
            IsReserved = true, ReserveCode = Guid.NewGuid().ToString("N"), Price = 1_600_000, PaymentPrice = required,
            OnlineAmount = required, Mode = (int)ClinicServiceModeEnum.InPerson, DoDate = Tomorrow(10), EndDate = Tomorrow(11),
            OwnerDecision = (int)ClinicReserveOwnerDecisionEnum.Pending, OwnerApprovalDeadline = DateTime.Now.AddMinutes(30),
            CreateDate = DateTime.Now };
        db.ClinicReserves.Add(reserve);
        await db.SaveChangesAsync();
        var transfer = await RecordAsync(db, "clinic", reserve.Id, world.BookerId, 600_000, reserve.Price, required);
        if (topUp > 0)
        {
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable);
            var target = $"clinic:{reserve.Id}:{transfer}";
            var payment = new Entities.Entities.Payment { CallBackTypeLabel = TransferSettlementService.CallbackLabel, CallBackId = target,
                UserId = world.BookerId, IsOnline = true, IsSuccess = true, Amount = topUp, GrossAmount = topUp, CreateDate = DateTime.Now };
            db.Payments.Add(payment);
            await db.SaveChangesAsync();
            Assert.True((await new TransferSettlementService(db).VerifyAsync(target, world.BookerId, topUp, false, payment.Id)).IsSuccess);
            payment.AppliedDate = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        reserve.OwnerApprovalDeadline = DateTime.Now.AddMinutes(-1);
        await db.SaveChangesAsync();
        var approval = NewApprovalService(fixture);
        await approval.ExpireOverdueAsync();
        await approval.ExpireOverdueAsync();
        var saved = await db.ClinicReserves.AsNoTracking().SingleAsync(r => r.Id == reserve.Id);
        Assert.True(saved.IsCancel);
        Assert.Equal((int)ClinicReserveOwnerDecisionEnum.Expired, saved.OwnerDecision);
        var refunds = await db.ReservationRefundRequests.AsNoTracking().Where(r => r.Kind == "clinic" && r.ReserveId == reserve.Id).ToListAsync();
        var pending = Assert.Single(refunds.Where(r => r.Status == "pending"));
        Assert.Equal(ClinicReserveRules.RefundLedgerName(reserve.Id), pending.SourceKey);
        Assert.Equal(expectedRefund, pending.Amount);
        if (required < 600_000) Assert.Contains(refunds, r => r.SourceKey == $"TransferSurplus:{transfer}" && r.Status == "withdrawn");
    }

    [Theory]
    [InlineData("school")]
    [InlineData("pansion")]
    public async Task ExtraServicesStayPayableAtVenueAndASmallDepositCanBePaidOnceFromWallet(string kind)
    {
        Assert.True(fixture.Available, "LocalDB required");
        using var db = fixture.NewContext();
        var seed = fixture.Seed();
        var user = seed.OtherUserId;
        const double deposit = 600_050;
        long id;
        if (kind == "pansion")
        {
            var reserve = new PansionReserve { BookerId = user, Pansion = new Pansion { Name = "Stay", ProviderId = seed.ProviderId },
                IsReserved = true, Price = deposit, PaymentPrice = deposit, FromDate = Tomorrow(12), CreateDate = DateTime.Now };
            db.PansionReserves.Add(reserve);
            await db.SaveChangesAsync();
            id = reserve.Id;
        }
        else
        {
            var reserve = new SchoolReserve { BookerId = user, SchoolCourse = new SchoolCourse { Name = "Video",
                    CourseTypeId = (int)Application.Common.Enumerable.Code.SchoolCourseTypeEnum.Video,
                    School = new School { Name = "School", ProviderId = seed.ProviderId } },
                IsReserved = true, Price = deposit, PaymentPrice = deposit, CreateDate = DateTime.Now };
            db.SchoolReserves.Add(reserve);
            await db.SaveChangesAsync();
            id = reserve.Id;
        }
        db.ReserveExtraPackageItems.AddRange(
            new() { Kind = kind, ReserveId = id, Name = "Current", Price = 100_000, ChangedAt = DateTime.UtcNow },
            new() { Kind = kind, ReserveId = id, Name = "Removed", Price = 80_000, Removed = true, PackageId = 1, ChangedAt = DateTime.UtcNow });
        var typeLabel = $"PaymentType_{char.ToUpperInvariant(kind[0])}{kind[1..]}Reserve";
        if (!await db.Codes.AnyAsync(c => c.Label == typeLabel)) db.Codes.Add(new() { Label = typeLabel, Name = typeLabel });
        await db.SaveChangesAsync();
        var transfer = await RecordAsync(db, kind, id, user, 600_000, deposit + 100_000, deposit);
        var finance = new TransferSettlementService(db);
        var view = (await finance.ReadAsync(kind, id, user, SettlementAudience.Booker, default)).Data;
        Assert.Equal(700_050d, view.TotalPrice);
        Assert.Equal(100_000d, view.PayAtVenue);
        Assert.Equal(50d, view.OutstandingAmount);
        Assert.True(view.WalletOnly);
        var request = new TransferPaymentInput(null, transfer, 50, true);
        Assert.False((await finance.CheckoutAsync(kind, id, user, request with { UseWallet = false }, default)).IsSuccess);
        var checkout = await finance.CheckoutAsync(kind, id, user, request, default);
        Assert.True(checkout.IsSuccess);
        var wallet = new WalletService(db, null!, null!, fixture.Mapper, null!, null!);
        var gateway = new PaymentService(context: db, mapper: fixture.Mapper, codeService: null!, walletService: wallet, merchantService: null!,
            pansionReserve: null!, schoolReserve: null!, groomerReserve: null!, clinicReserve: null!, coachReserve: null!, productOrderService: null!,
            tripService: null!, cargoService: null!, pastilAiSubscriptionActivator: null!, consultationPurchaseActivator: null!, rebateService: null!,
            paymentTestModeService: null!, currentUserHelper: null!, httpContextAccessor: new HttpContextAccessor(),
            configuration: new ConfigurationBuilder().Build(), logger: NullLogger<PaymentService>.Instance,
            postCommit: new PostCommitQueue(null!, NullLogger<PostCommitQueue>.Instance));
        Assert.False((await gateway.StartPayment(checkout.Data)).IsSuccess);
        Assert.True((await finance.ReadAsync(kind, id, user, SettlementAudience.Booker, default)).Data.CanPay);
        db.Wallets.Add(new() { UserId = user, Name = "Wallet balance", IsIncrease = true, Amount = 1_000, CreateDate = DateTime.Now });
        await db.SaveChangesAsync();
        checkout = await finance.CheckoutAsync(kind, id, user, request, default);
        Assert.True((await gateway.StartPayment(checkout.Data)).IsSuccess);
        Assert.False((await finance.CheckoutAsync(kind, id, user, request, default)).IsSuccess);
        Assert.Equal(950d, await wallet.GetAmountValueAsync(user));
        var receipt = await db.Set<ReservationTransferSettlement>().AsNoTracking().SingleAsync(r => r.TransferId == transfer);
        Assert.NotNull(receipt.PaymentId);
        Assert.Single(await db.Wallets.Where(w => w.PaymentId == receipt.PaymentId && !w.IsIncrease).ToListAsync());
    }

    private static async Task<long> RecordAsync(DataBaseContext db, string kind, long id, long user, double original, double total, double deposit)
    {
        var finance = new TransferSettlementService(db);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable);
        var history = new ReservationTransfer { Kind = kind, ReserveId = id, PreviewToken = Guid.NewGuid().ToString("N"),
            FromVenueId = 1, ToVenueId = 2, AdminId = user, CreatedAt = DateTime.Now, Reason = "Transfer",
            SourceJson = "{}", DestinationJson = "{}", PreviewJson = "{}" };
        db.ReservationTransfers.Add(history);
        await db.SaveChangesAsync();
        var quote = await finance.QuoteAsync(kind, id, original, deposit, default);
        Assert.True(await finance.RecordAsync(kind, id, user, history.Id, original, total, deposit, quote, default));
        await tx.CommitAsync();
        return history.Id;
    }
}
