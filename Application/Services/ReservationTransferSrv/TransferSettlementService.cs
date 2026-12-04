using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.CoachSrvs.CoachReserveSrv;
using Application.Services.GroomerSrvs.GroomerReserveSrv;
using Application.Services.SchoolSrvs.SchoolReserveSrv;
using Application.Services.Order.PaymentSrv;
using Application.Services.Order.PaymentSrv.Dto;
using Application.Services.ReservationReviewSrv;
using Application.Services.ReserveCompleteSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationTransferSrv;

public sealed record TransferFinanceQuote(double NetPaid, double OutstandingAmount, double RefundAmount, bool PaymentPending);
public sealed record TransferSettlementView(long TransferId, double TotalPrice, double RequiredDeposit, double NetPaid,
    double OutstandingAmount, double RefundAmount, string RefundStatus, double PayAtVenue, bool PaymentPending,
    bool CanPay, bool CanCollect, bool WalletOnly);
public sealed record TransferCollectionInput(long TransferId, double Amount);
public sealed record TransferPaymentInput(long? MerchantId, long? TransferId = null, double? Amount = null, bool UseWallet = false);
public enum SettlementAudience { Booker, Provider, Admin }

public sealed class TransferSettlementService
{
    public const string CallbackLabel = "ReservationTransfer";
    public const string BankCheck = "نتیجهٔ پرداخت درگاه هنوز مشخص نشده است. پس از تعیین تکلیف پرداخت دوباره بررسی کنید.";
    public const string CollectBeforeCompletion = "پیش از تکمیل رزرو، کسری پیش‌پرداخت انتقال را از درگاه یا در مرکز تسویه کنید.";
    private const string RefundPrefix = "TransferSurplus:";
    private readonly IDataBaseContext db;
    public TransferSettlementService(IDataBaseContext db) => this.db = db;

    private IQueryable<ReservationTransferSettlement> Rows(string kind, long id) =>
        db.Set<ReservationTransferSettlement>().Where(x => x.Kind == kind && x.ReserveId == id);
    private IQueryable<ReservationRefundRequest> Refunds(string kind, long id) =>
        db.ReservationRefundRequests.Where(x => x.Kind == kind && x.ReserveId == id && !x.SourceKey.StartsWith("PaymentRefund:"));
    private Task LockAsync(string kind, long id, CancellationToken ct) =>
        db.AcquireTransactionLockAsync($"reserve-edit:{kind}:{id}", cancellationToken: ct);
    private static string Target(string kind, long id, long transferId) =>
        FormattableString.Invariant($"{kind}:{id}:{transferId}");
    private static string RefundKey(long transferId) => RefundPrefix + transferId.ToString(CultureInfo.InvariantCulture);
    public static bool ParseTarget(string value, out string kind, out long id, out long transferId)
    {
        var fields = value?.Split(':');
        kind = fields?.FirstOrDefault();
        id = transferId = 0;
        return fields?.Length == 3 && ReservationRefundService.ValidKind(kind) &&
            long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0 &&
            long.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out transferId) && transferId > 0;
    }

    private async Task<double> OriginalAsync(string kind, long id, double originalPaid, CancellationToken ct)
    {
        var recorded = await Rows(kind, id).AsNoTracking().Select(x => (double?)x.OriginalPaid).FirstOrDefaultAsync(ct);
        if (recorded.HasValue) return recorded.Value;
        // Package removals already reduced the reservation's PaymentPrice, including requests awaiting review.
        // Restore that basis once, then deduct only outstanding or approved refund obligations.
        var adjustments = await Refunds(kind, id).Where(r =>
            r.SourceKey.StartsWith("VenuePackageRefund:") || r.SourceKey.StartsWith("ClinicPackageRefund:"))
            .SumAsync(r => r.Amount, ct);
        return originalPaid + adjustments;
    }

    private async Task<double> BalanceAsync(string kind, long id, double originalPaid, bool reusePendingSurplus, CancellationToken ct)
    {
        var original = await OriginalAsync(kind, id, originalPaid, ct);
        var received = await Rows(kind, id).SumAsync(r => r.ReceivedAmount, ct);
        var deductions = await Refunds(kind, id).Where(r => r.Status == "approved" ||
            r.Status == "pending" && (!reusePendingSurplus || !r.SourceKey.StartsWith(RefundPrefix))).SumAsync(r => r.Amount, ct);
        return Math.Max(0, original + received - deductions);
    }

    private Task<bool> HasPendingAsync(string target, CancellationToken ct)
    {
        var liveSince = DateTime.Now - PaymentAttemptRules.PendingAttemptLifetime;
        return db.Payments.AsNoTracking().AnyAsync(p => p.CallBackTypeLabel == CallbackLabel && p.CallBackId == target &&
            p.AppliedDate == null && (p.IsSuccess == true || p.IsSuccess == null &&
                (p.CreateDate >= liveSince || p.GatewayStatus == PaymentAttemptRules.VerifyingGatewayStatus ||
                 p.GatewayStatus == PaymentAttemptRules.TransferBankPending || p.GatewayStatus == PaymentAttemptRules.TransferVerifyingPending)
                 || p.GatewayStatus == "REVERSE_UNKNOWN"), ct);
    }

    // Retire an abandoned link before another tender takes its place. A callback can only claim a still-undecided row.
    private Task<int> ExpireAbandonedAsync(string target, CancellationToken ct)
    {
        var cutoff = DateTime.Now - PaymentAttemptRules.PendingAttemptLifetime;
        return db.Payments.Where(p => p.CallBackTypeLabel == CallbackLabel && p.CallBackId == target && p.AppliedDate == null &&
            p.IsSuccess == null && p.GatewayStatus == null && p.CreateDate < cutoff)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsSuccess, false).SetProperty(p => p.GatewayStatus, "EXPIRED"), ct);
    }

    public async Task<TransferFinanceQuote> QuoteAsync(string kind, long reserveId, double originalPaid, double requiredDeposit, CancellationToken ct)
    {
        var latest = await Rows(kind, reserveId).AsNoTracking().MaxAsync(r => (long?)r.TransferId, ct);
        var net = await BalanceAsync(kind, reserveId, originalPaid, true, ct);
        var pending = latest.HasValue && await HasPendingAsync(Target(kind, reserveId, latest.Value), ct);
        return new(net, Math.Max(0, requiredDeposit - net), Math.Max(0, net - requiredDeposit), pending);
    }

    public async Task<bool> RecordAsync(string kind, long reserveId, long bookerId, long transferId, double originalPaid,
        double totalPrice, double requiredDeposit, TransferFinanceQuote expected, CancellationToken ct)
    {
        if (db.CurrentTransaction == null) throw new InvalidOperationException("Transfer settlement requires the reservation transaction.");
        if (!ReservationRefundService.ValidKind(kind) || bookerId <= 0 || transferId <= 0 || !double.IsFinite(totalPrice) ||
            !double.IsFinite(requiredDeposit) || !double.IsFinite(originalPaid) || requiredDeposit < 0 || totalPrice < requiredDeposit || originalPaid < 0)
            return false;
        await LockAsync(kind, reserveId, ct);
        var previous = await Rows(kind, reserveId).MaxAsync(r => (long?)r.TransferId, ct);
        if (previous.HasValue) await ExpireAbandonedAsync(Target(kind, reserveId, previous.Value), ct);
        var quote = await QuoteAsync(kind, reserveId, originalPaid, requiredDeposit, ct);
        if (quote != expected || quote.PaymentPending) return false;
        var original = await OriginalAsync(kind, reserveId, originalPaid, ct);
        await WithdrawPendingSurplusAsync(kind, reserveId, ct);
        db.Set<ReservationTransferSettlement>().Add(new() { TransferId = transferId, Kind = kind, ReserveId = reserveId,
            BookerId = bookerId, OriginalPaid = original, RequiredDeposit = requiredDeposit, TotalPrice = totalPrice,
            NetPaidAtTransfer = quote.NetPaid });
        await db.SaveChangesAsync(ct);
        return await new ReservationRefundService(db).QueueAsync(kind, reserveId, bookerId, quote.RefundAmount,
            RefundKey(transferId), "مازاد پیش‌پرداخت پس از انتقال رزرو", ct: ct);
    }

    private Task<int> WithdrawPendingSurplusAsync(string kind, long id, CancellationToken ct) =>
        Refunds(kind, id).Where(r => r.SourceKey.StartsWith(RefundPrefix) && r.Status == "pending")
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, "withdrawn").SetProperty(r => r.DecidedAt, DateTime.Now)
                .SetProperty(r => r.DecisionNote, "مبلغ در تسویهٔ جدید همین رزرو محاسبه شد."), ct);

    // The caller holds the reservation lock. A full cancellation replaces pending surplus with one refund for all funds.
    public async Task<double> CancellationBaseAsync(string kind, long id, double legacyPaid, bool full, CancellationToken ct = default)
    {
        if (!await Rows(kind, id).AnyAsync(ct)) return legacyPaid;
        var net = await BalanceAsync(kind, id, legacyPaid, full, ct);
        if (full) await WithdrawPendingSurplusAsync(kind, id, ct);
        return net;
    }

    // Release the unpaid portion first. Only funds exceeding the remaining deposit are refundable.
    public async Task<double> PackageRefundAsync(string kind, long id, double previousDeposit, double reduction)
    {
        if (reduction <= 0 || !await Rows(kind, id).AnyAsync()) return reduction;
        var paid = await BalanceAsync(kind, id, previousDeposit, false, default);
        return Math.Clamp(paid - Math.Max(0, previousDeposit - reduction), 0, reduction);
    }

    private sealed record ReservationState(long Booker, long Venue, long? Provider, bool DestinationAccepted, bool Active, double Price,
        double Deposit, string Code, DateTime? VisitDate, string VisitTime)
    {
        public bool VisitStarted
        {
            get
            {
                if (VisitDate is not DateTime date) return false;
                if (VisitTime != null)
                {
                    if (!TimeSpan.TryParse(VisitTime, out var clock)) return false;
                    date = date.Date + clock;
                }
                return date <= DateTime.Now;
            }
        }
    }
    private Task<ReservationState> StateAsync(string kind, long id, CancellationToken ct) => kind switch
    {
        "clinic" => db.ClinicReserves.AsNoTracking().Where(r => r.Id == id).Select(r => new ReservationState(r.BookerId, r.ClinicId, r.Clinic.ProviderId,
            r.OwnerDecision == (int)ClinicReserveOwnerDecisionEnum.Approved,
            r.IsReserved && !r.IsCancel && !r.Permitted && r.DoneDate == null && r.Status != 2, r.Price - r.RebatePrice, r.PaymentPrice, r.ReserveCode,
            r.Mode == (int)Entities.Entities.ClinicField.ClinicServiceModeEnum.Online ? (DateTime?)null : r.DoDate, null)).FirstOrDefaultAsync(ct),
        "coach" => db.CoachReserves.AsNoTracking().Where(r => r.Id == id).Select(r => new ReservationState(r.BookerId, r.CoachId, r.Coach.ProviderId,
            r.OwnerDecision == (int)CoachReserveOwnerDecisionEnum.Approved,
            r.IsReserved && !r.IsCancel && !r.Permitted && r.DoneDate == null && r.Status != 2, r.Price - r.RebatePrice, r.PaymentPrice, r.ReserveCode,
            r.Mode == (int)Entities.Entities.CoachField.CoachServiceModeEnum.Online ? (DateTime?)null : r.DoDate, null)).FirstOrDefaultAsync(ct),
        "groomer" => db.GroomerReserves.AsNoTracking().Where(r => r.Id == id).Select(r => new ReservationState(r.BookerId, r.GroomerId, r.Groomer.ProviderId,
            r.OwnerDecision == (int)GroomerReserveOwnerDecisionEnum.Approved,
            r.IsReserved && !r.IsCancel && !r.Permitted && r.DoneDate == null && r.Status != 2, r.Price - r.RebatePrice, r.PaymentPrice, r.ReserveCode,
            r.DoDate, null)).FirstOrDefaultAsync(ct),
        "pansion" => db.PansionReserves.AsNoTracking().Where(r => r.Id == id).Select(r => new ReservationState(r.BookerId, r.PansionId, r.Pansion.ProviderId,
            r.OwnerDecision == (int)PansionReserveOwnerDecisionEnum.Approved,
            r.IsReserved && !r.IsCancel && !r.Permitted && r.DoneDate == null && r.StatusId != (long)PansionReserveStatusEnum.PansionReserveState_Complete,
            r.Price - r.RebatePrice, r.PaymentPrice, r.ReserveCode, r.SchoolCreateDate ?? r.FromDate,
            r.SchoolCreateDate.HasValue ? r.StartTime : null)).FirstOrDefaultAsync(ct),
        "school" => db.SchoolReserves.AsNoTracking().Where(r => r.Id == id).Select(r => new ReservationState(r.BookerId, r.SchoolCourse.SchoolId, r.SchoolCourse.School.ProviderId,
            r.OwnerDecision == SchoolReserveRules.AcceptanceNotRequired || r.OwnerDecision == SchoolReserveRules.Accepted,
            r.IsReserved && !r.IsCancel && !r.Permitted && r.DoneDate == null && r.StatusId != (int)SchoolReserveStatusEnum.Complete,
            r.Price - r.RebatePrice, r.PaymentPrice, r.ReserveCode,
            r.SchoolCourse.CourseTypeId == (int)SchoolCourseTypeEnum.InPerson ? r.ScheduledAt : null, null)).FirstOrDefaultAsync(ct),
        _ => Task.FromResult<ReservationState>(null)
    };

    private async Task<bool> ProviderAccessAsync(string kind, long id, long user, ReservationState state, bool write, CancellationToken ct)
    {
        if (kind is "school" or "pansion")
            return await new StaySchoolReserveCompletion(db).OwnsVenueAsync(kind, state.Venue, user, write);
        if (write)
            return kind switch
            {
                "clinic" => await db.Clinics.AnyAsync(v => v.Id == state.Venue && v.OwnerId == user, ct),
                "coach" => await db.Coaches.AnyAsync(v => v.Id == state.Venue && v.OwnerId == user, ct),
                "groomer" => await db.Groomers.AnyAsync(v => v.Id == state.Venue && v.OwnerId == user, ct),
                _ => false
            };
        return (await ReserveInvoiceAccess.CheckAsync(db, kind, id, user, false, ct)).CanRead;
    }

    public async Task<BaseResultDto<TransferSettlementView>> ReadAsync(string kind, long id, long user, SettlementAudience audience, CancellationToken ct)
    {
        if (!ReservationRefundService.ValidKind(kind) || id <= 0 || user <= 0) return new(false, Resource.Notification.NothingFound, null);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await LockAsync(kind, id, ct);
        var state = await StateAsync(kind, id, ct);
        if (state == null || audience == SettlementAudience.Booker && state.Booker != user ||
            audience == SettlementAudience.Provider && !await ProviderAccessAsync(kind, id, user, state, false, ct))
            return new(false, Resource.Notification.NothingFound, null);
        var row = await Rows(kind, id).AsNoTracking().OrderByDescending(r => r.TransferId).FirstOrDefaultAsync(ct);
        if (row == null) return new(true, (TransferSettlementView)null);
        var net = await BalanceAsync(kind, id, row.OriginalPaid, false, ct);
        var outstanding = state.Active && row.ReceivedAmount == 0 ? Math.Max(0, state.Deposit - net) : 0;
        var pending = await HasPendingAsync(Target(kind, id, row.TransferId), ct);
        var available = outstanding > 0 && !pending;
        var source = RefundKey(row.TransferId);
        var refund = await Refunds(kind, id).AsNoTracking().Where(r => r.SourceKey == source).Select(r => new { r.Amount, r.Status }).FirstOrDefaultAsync(ct);
        var heldForRefund = await Refunds(kind, id).Where(r => r.Status == "pending").SumAsync(r => r.Amount, ct);
        var extra = kind is "school" or "pansion" ? await db.ReserveExtraPackageItems.Where(s =>
            s.Kind == kind && s.ReserveId == id && !s.Removed).SumAsync(s => s.Price, ct) : 0;
        var total = state.Price + extra;
        var walletOnly = audience == SettlementAudience.Booker && outstanding > 0 && outstanding < PaymentAmountHelper.MinimumGatewayAmount &&
            (outstanding < PaymentAmountHelper.MinimumParsianAmount || !await db.Merchants.AnyAsync(m => m.Active &&
                m.BankId == (long)Application.Common.Enumerable.MerchantEnum.parsian, ct));
        var result = new TransferSettlementView(row.TransferId, total, state.Deposit, net + heldForRefund, outstanding, refund?.Amount ?? 0,
            refund?.Status, Math.Max(0, total - state.Deposit), pending, audience == SettlementAudience.Booker && available,
            audience == SettlementAudience.Provider && available && state.DestinationAccepted && state.VisitStarted && state.Provider.HasValue &&
                await ProviderAccessAsync(kind, id, user, state, true, ct), walletOnly);
        await tx.CommitAsync(ct);
        return new(true, result);
    }

    public async Task<bool> HasOutstandingAsync(string kind, long id, CancellationToken ct = default)
    {
        var row = await Rows(kind, id).AsNoTracking().OrderByDescending(x => x.TransferId).FirstOrDefaultAsync(ct);
        if (row == null || row.ReceivedAmount > 0) return false;
        var state = await StateAsync(kind, id, ct);
        return state != null && state.Deposit > await BalanceAsync(kind, id, row.OriginalPaid, false, ct);
    }

    public async Task<BaseResultDto> CollectAsync(string kind, long id, long user, long actor, TransferCollectionInput input, CancellationToken ct)
    {
        if (input == null || input.TransferId <= 0 || !double.IsFinite(input.Amount) || input.Amount <= 0 || actor <= 0)
            return new(false, Resource.Notification.InvalidData);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await LockAsync(kind, id, ct);
        var state = await StateAsync(kind, id, ct);
        if (state == null || !state.Provider.HasValue || !await ProviderAccessAsync(kind, id, user, state, true, ct))
            return new(false, Resource.Notification.AccessDenied);
        var row = await Rows(kind, id).AsTracking().OrderByDescending(x => x.TransferId).FirstOrDefaultAsync(ct);
        if (row == null || row.TransferId != input.TransferId) return new(false, Resource.Notification.InvalidData);
        if (row.CashReceivedBy.HasValue && row.ReceivedAmount == input.Amount)
            return new(true, "دریافت حضوری این مبلغ قبلاً ثبت شده است.");
        if (!state.DestinationAccepted) return new(false, "مرکز مقصد باید پیش از ثبت وصول حضوری رزرو را تأیید کند.");
        if (!state.VisitStarted) return new(false, "ثبت وصول حضوری از زمان شروع نوبت حضوری امکان‌پذیر است.");
        var target = Target(kind, id, row.TransferId);
        await ExpireAbandonedAsync(target, ct);
        if (await HasPendingAsync(target, ct)) return new(false, BankCheck);
        var net = await BalanceAsync(kind, id, row.OriginalPaid, false, ct);
        if (!state.Active || row.ReceivedAmount != 0 || state.Deposit - net != input.Amount)
            return new(false, "مبلغ قابل وصول تغییر کرده است. جزئیات رزرو را دوباره باز کنید.");
        row.ReceivedAmount = input.Amount;
        row.ReceivedAt = DateTime.Now;
        row.CashReceivedBy = actor;
        row.CashVenueId = state.Venue;
        row.CashProviderId = state.Provider;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(true, "دریافت حضوری ثبت شد.");
    }

    public async Task<BaseResultDto<PaymentStartDto>> CheckoutAsync(string kind, long id, long user, TransferPaymentInput input, CancellationToken ct)
    {
        var view = await ReadAsync(kind, id, user, SettlementAudience.Booker, ct);
        if (!view.IsSuccess || view.Data == null || view.Data.OutstandingAmount <= 0)
            return new(false, "کسری پیش‌پرداخت قابل پرداختی وجود ندارد.", null);
        if (input?.TransferId is long expectedId && expectedId != view.Data.TransferId ||
            input?.Amount is double expectedAmount && expectedAmount != view.Data.OutstandingAmount)
            return new(false, "ماندهٔ رزرو تغییر کرده است. مبلغ تازه را دوباره بررسی کنید.", null);
        var useWallet = input?.UseWallet == true;
        if (useWallet != view.Data.WalletOnly)
            return new(false, view.Data.WalletOnly ? "این مبلغ کمتر از حداقل درگاه است. پرداخت از کیف پول را انتخاب کنید." : "برای پرداخت این مبلغ، درگاه را انتخاب کنید.", null);
        var name = $"PaymentType_{char.ToUpperInvariant(kind[0])}{kind[1..]}Reserve";
        var typeId = await db.Codes.AsNoTracking().Where(c => c.Label == name).Select(c => c.Id).FirstOrDefaultAsync(ct);
        if (typeId == 0) return new(false, Resource.Notification.InvalidData, null);
        return new(true, new PaymentStartDto { UserId = user, MerchantId = useWallet ? null : input?.MerchantId, TypeId = typeId, IsOnline = true,
            Amount = useWallet ? 0 : view.Data.OutstandingAmount, WalletAmount = useWallet ? view.Data.OutstandingAmount : 0,
            GrossAmount = view.Data.OutstandingAmount, CallBackTypeLabel = CallbackLabel,
            CallBackId = Target(kind, id, view.Data.TransferId) });
    }

    public async Task<string> ReferenceCodeAsync(string target)
    {
        if (!ParseTarget(target, out var kind, out var id, out _)) return null;
        return (await StateAsync(kind, id, default))?.Code;
    }

    // Both gateway start and verified application call this inside their own serializable transaction.
    public async Task<BaseResultDto> VerifyAsync(string target, long user, double amount, bool starting, long? paymentId = null)
    {
        if (!ParseTarget(target, out var kind, out var id, out var transferId)) return new(false, Resource.Notification.InvalidData);
        await LockAsync(kind, id, default);
        var state = await StateAsync(kind, id, default);
        var row = await Rows(kind, id).AsTracking().OrderByDescending(x => x.TransferId).FirstOrDefaultAsync();
        if (state == null || !state.Active || state.Booker != user || row == null || row.TransferId != transferId ||
            row.ReceivedAmount > 0 || amount <= 0 || state.Deposit - await BalanceAsync(kind, id, row.OriginalPaid, false, default) != amount)
            return new(false, "مانده یا وضعیت رزرو تغییر کرده است.");
        if (starting && await HasPendingAsync(target, default)) return new(false, BankCheck);
        if (paymentId.HasValue)
        {
            row.PaymentId = paymentId;
            row.ReceivedAmount = amount;
            row.ReceivedAt = DateTime.Now;
        }
        return new(true);
    }
}
