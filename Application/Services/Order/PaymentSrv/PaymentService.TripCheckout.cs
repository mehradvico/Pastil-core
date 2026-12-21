using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Services.Order.PaymentSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.TripSrv.TripSrv.Dto;
using Application.Services.TripSrv.TripSrv.Iface;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace Application.Services.Order.PaymentSrv;

public partial class PaymentService
{
    private const string TripCheckoutLabel = nameof(PaymentCallbackTypeEnum.TripCheckout);
    private const int TripQuoteChanged = 4606;
    private const int TripCheckoutPending = 4607;

    public async Task<BaseResultDto<TripCheckoutQuote>> QuoteTripCheckoutAsync(TripCheckoutRequest request, long userId)
    {
        var (_, quote, _) = await PrepareTripCheckoutAsync(request, userId);
        return quote;
    }

    public async Task<BaseResultDto<TripCheckoutStatus>> StartTripCheckoutAsync(TripCheckoutStartRequest request, long userId)
    {
        if (request.CheckoutId == Guid.Empty || request.Selection == null)
            return new(false, Resource.Notification.InvalidData, null);
        if (!TryGetIdempotencyKey(out var key, out var keyError) || key == null)
            return new(false, keyError ?? Resource.Notification.PaymentIdempotencyKeyHeaderMustBeValidUuid, null);

        var target = TripCheckoutTarget(userId, request.CheckoutId);
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
        var existing = await _context.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.IdempotencyKey == key);
        if (existing != null)
        {
            if (existing.UserId != userId || existing.CallBackTypeLabel != TripCheckoutLabel || existing.CallBackId != target ||
                ReadTripCheckoutDraft(existing)?.RequestFingerprint != fingerprint)
                return new(false, Resource.Notification.PaymentIdempotencyKeyAlreadyUsedForDifferentCheckout, null);

            return ReplayTripCheckout(existing);
        }

        var (draft, quote, rebateId) = await PrepareTripCheckoutAsync(request.Selection, userId);
        if (!quote.IsSuccess)
            return new(false, quote.Messages, null, quote.Code);

        var price = quote.Data;
        if (price.GrossAmount != request.ExpectedGrossAmount || price.WalletAmount != request.ExpectedWalletAmount ||
            price.Amount != request.ExpectedAmount || price.TripRevision != request.ExpectedTripRevision)
            return new(false, "مبلغ یا اطلاعات سفر تغییر کرده است. قیمت را دوباره دریافت کنید.", null, TripQuoteChanged);

        var result = await StartPayment(new PaymentStartDto
        {
            UserId = userId,
            User = new Application.Services.Dto.UserMinVDto
            {
                Id = userId,
                Email = _currentUserHelper.CurrentUser?.Email,
                Mobile = _currentUserHelper.CurrentUser?.Mobile
            },
            IsOnline = true,
            TripId = draft.TripId,
            MerchantId = request.MerchantId,
            TypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_Trip.ToString()),
            CallBackTypeLabel = TripCheckoutLabel,
            CallBackId = target,
            TripCheckoutDraft = draft with { RequestFingerprint = fingerprint },
            RebateId = rebateId,
            GrossAmount = price.GrossAmount,
            RebateAmount = price.RebateAmount,
            WalletAmount = price.WalletAmount,
            Amount = price.Amount
        });

        if (result is BaseResultDto<TripCheckoutStatus> checkoutResult)
            return checkoutResult;

        var saved = await _context.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId &&
            p.CallBackTypeLabel == TripCheckoutLabel && p.CallBackId == target && p.IdempotencyKey == key);
        if (saved?.TripCheckoutSupersededAt.HasValue == true)
            return ReplayTripCheckout(saved);
        return new(result.IsSuccess, result.Messages, saved == null ? null : MapTripCheckoutStatus(saved, request.CheckoutId), result.Code);
    }

    public async Task<BaseResultDto<TripCheckoutStatus>> GetTripCheckoutAsync(Guid checkoutId, long userId)
    {
        var target = TripCheckoutTarget(userId, checkoutId);
        var payment = await _context.Payments.AsNoTracking().Where(p => p.UserId == userId &&
                p.CallBackTypeLabel == TripCheckoutLabel && p.CallBackId == target)
            .OrderByDescending(p => p.AppliedDate.HasValue).ThenByDescending(p => p.Id).FirstOrDefaultAsync();
        return payment == null ? new(false, Resource.Notification.NothingFound, null) : new(true, MapTripCheckoutStatus(payment, checkoutId));
    }

    private async Task<(TripCheckoutDraft Draft, BaseResultDto<TripCheckoutQuote> Quote, long? RebateId)> PrepareTripCheckoutAsync(TripCheckoutRequest request, long userId)
    {
        var draftResult = await _tripService.PrepareTripCheckoutAsync(request, userId);
        if (!draftResult.IsSuccess)
            return (null, new(false, draftResult.Messages, null, draftResult.Code), null);

        var draft = draftResult.Data;
        var gross = draft.GrossAmount;
        double rebateAmount = 0;
        long? rebateId = null;
        if (!string.IsNullOrWhiteSpace(request.RebateCode))
        {
            if (draft.TripId.HasValue)
                return (null, new(false, "کد تخفیف فقط در پرداخت اولیه سفر قابل استفاده است.", null), null);
            var rebate = _rebateService.GetRebateByCodeAsync(gross, userId, RebateTypeLabels.Trip, request.RebateCode.Trim());
            if (!rebate.IsSuccess)
                return (null, new(false, rebate.Messages, null, rebate.Code), null);
            rebateAmount = rebate.Data.FinalPrice;
            if (!double.IsFinite(rebateAmount) || rebateAmount < 0 || rebateAmount > gross)
                return (null, new(false, Resource.Notification.AmountNotCorrect, null), null);
            rebateId = rebate.Data.Id;
        }

        var payable = gross - rebateAmount;
        var wallet = request.FromWallet
            ? PaymentAmountHelper.GetWalletContribution(await _walletService.GetAmountValueAsync(userId), payable)
            : 0;
        return (draft, new(true, new TripCheckoutQuote(draft.TripId, draft.TripRevision, draft.CurrentTripPrice,
            draft.CurrentTripPrice + gross, gross, rebateAmount, wallet, payable - wallet)), rebateId);
    }

    private async Task<BaseResultDto> GuardTripCheckoutStartAsync(PaymentStartDto dto)
    {
        if (dto.TripCheckoutDraft == null)
            return new(false, Resource.Notification.InvalidData);

        var liveSince = DateTime.Now - PaymentAttemptRules.PendingAttemptLifetime;
        var verifyingSince = DateTime.UtcNow - PaymentAttemptRules.TransferVerifyLease;
        var rows = _context.Payments.AsNoTracking().Where(p => p.UserId == dto.UserId && p.CallBackTypeLabel == TripCheckoutLabel);
        if (await rows.AnyAsync(p => p.CallBackId == dto.CallBackId && p.AppliedDate != null))
            return PaymentAttemptRules.AlreadyPaid(Resource.Notification.PaymentTargetAlreadyPaid, TripCheckoutLabel, dto.CallBackId);
        if (await rows.AnyAsync(p => p.CallBackId == dto.CallBackId && p.TripId != dto.TripId))
            return new(false, Resource.Notification.InvalidData);

        // A null TripId groups bookings before creation. Extras are scoped to the existing trip.
        var candidates = rows.Where(p => p.TripId == dto.TripId && p.AppliedDate == null && p.TripCheckoutSupersededAt == null);
        var open = await candidates.Where(p => p.IsSuccess == true || p.IsSuccess == null &&
                (p.CreateDate >= liveSince || p.TransferVerificationStartedAt >= verifyingSince))
            .OrderByDescending(p => p.Id).ToListAsync();
        var confirming = open.FirstOrDefault(p => IsTripCheckoutConfirming(p, liveSince, verifyingSince));
        if (confirming != null)
            return TripCheckoutConfirmationPending(MapTripCheckoutStatus(confirming, GetTripCheckoutId(confirming), liveSince, verifyingSince));

        var target = await _tripService.ValidateTripCheckoutTargetAsync(dto.TripCheckoutDraft, dto.UserId.Value);
        if (!target.IsSuccess)
            return target;

        // Keep the bank outcome independent so the old link can still be verified and refunded.
        DateTimeOffset? supersededAt = DateTimeOffset.UtcNow;
        await candidates.Where(p => p.IsSuccess == null && p.CreateDate >= liveSince)
            .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.TripCheckoutSupersededAt, supersededAt));
        return target;
    }

    private async Task<BaseResultDto> ValidateTripCheckoutPaymentAsync(Payment payment)
    {
        if (payment.TripCheckoutSupersededAt.HasValue)
            return new(false, Resource.Notification.PaymentAttemptSuperseded);
        if (payment.CreateDate < DateTime.Now - PaymentAttemptRules.PendingAttemptLifetime)
            return new(false, "مهلت پرداخت پت‌رسان پایان یافته است. درخواست پرداخت را دوباره ثبت کنید.");

        var draft = ReadTripCheckoutDraft(payment);
        if (draft == null || (draft.Booking != null) == draft.TripId.HasValue || draft.TripId != payment.TripId ||
            !SnapshotMatches(payment, draft.GrossAmount, payment.RebateAmount, payment.WalletAmount,
                draft.GrossAmount - payment.RebateAmount - payment.WalletAmount) ||
            payment.GatewayStatus?.StartsWith("TEST_", StringComparison.Ordinal) == true ||
            payment.WalletAmount + payment.RebateAmount > draft.GrossAmount ||
            draft.TripId.HasValue && (payment.RebateId.HasValue || payment.RebateAmount != 0))
            return new(false, Resource.Notification.InvalidData);

        if (!payment.RebateId.HasValue)
            return payment.RebateAmount == 0 ? new(true) : new(false, Resource.Notification.InvalidData);

        var rebate = await _context.Rebate.AsTracking().FirstOrDefaultAsync(r => r.Id == payment.RebateId.Value);
        return rebate == null
            ? new(false, Resource.Notification.ThisDiscountCodeExpired)
            : ValidateAppliedRebate(rebate, draft.GrossAmount, payment.UserId, RebateTypeLabels.Trip, payment.RebateAmount);
    }

    private async Task<BaseResultDto> ApplyTripCheckoutPaymentAsync(Payment payment)
    {
        var draft = ReadTripCheckoutDraft(payment);
        var applied = await _tripService.ApplyPaidTripCheckoutAsync(payment, draft);
        if (!applied.IsSuccess)
            return applied;

        payment.TripId = applied.Data;
        if (payment.WalletAmount > 0)
        {
            var debit = await _walletService.InsertAsyncDto(new WalletDto
            {
                Name = draft.TripId.HasValue ? $"پرداخت تکمیلی پت‌رسان ({payment.PaymentCode})" : $"پرداخت پت‌رسان ({payment.PaymentCode})",
                PaymentId = payment.Id,
                TripId = draft.TripId.HasValue ? null : applied.Data,
                UserId = payment.UserId,
                Amount = payment.WalletAmount,
                IsIncrease = false,
                Painding = false
            });
            if (!debit.IsSuccess)
                return debit;
        }

        if (!draft.TripId.HasValue)
        {
            var tripId = applied.Data;
            _postCommit.Add("announce-paid-trip-checkout", services => services.GetRequiredService<ITripService>().AnnouncePaidTripCheckoutAsync(tripId));
        }
        return new(true);
    }

    private static TripCheckoutDraft ReadTripCheckoutDraft(Payment payment)
    {
        if (string.IsNullOrWhiteSpace(payment.TripCheckoutDraft))
            return null;
        try { return JsonSerializer.Deserialize<TripCheckoutDraft>(payment.TripCheckoutDraft); }
        catch (JsonException) { return null; }
    }

    private async Task<bool> TryMarkPaymentVerifyingAsync(Payment payment)
    {
        if (payment.CallBackTypeLabel != TripCheckoutLabel)
            return await PaymentAttemptRules.TryMarkVerifyingAsync(_context, payment.Id);

        await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        await _context.AcquireTransactionLockAsync(TripCheckoutLock(payment.UserId));
        var claimed = await PaymentAttemptRules.TryMarkVerifyingAsync(_context, payment.Id);
        await transaction.CommitAsync();
        return claimed;
    }

    private static BaseResultDto<TripCheckoutStatus> ReplayTripCheckout(Payment payment)
    {
        var liveSince = DateTime.Now - PaymentAttemptRules.PendingAttemptLifetime;
        var verifyingSince = DateTime.UtcNow - PaymentAttemptRules.TransferVerifyLease;
        var recorded = MapTripCheckoutStatus(payment, GetTripCheckoutId(payment), liveSince, verifyingSince);
        return recorded.Status switch
        {
            "failed" or "expired" => new(false, Resource.Notification.PaymentPreviousCheckoutAttemptFailed, recorded),
            "superseded" => new(false, Resource.Notification.PaymentAttemptSuperseded, recorded),
            "refundedToWallet" => new(false, Resource.Notification.PaymentRefundedToWallet, recorded),
            "reversedToCard" => new(false, Resource.Notification.PaymentReversedToCard, recorded),
            "refundPending" => new(false, Resource.Notification.PaymentReverseInReview, recorded),
            "processing" when IsTripCheckoutConfirming(payment, liveSince, verifyingSince) => TripCheckoutConfirmationPending(recorded),
            _ => new(true, recorded)
        };
    }

    private static BaseResultDto<TripCheckoutStatus> TripCheckoutConfirmationPending(TripCheckoutStatus payment) =>
        new(false, "پرداخت قبلی در حال تأیید یا اعمال روی سفر است.", payment, TripCheckoutPending);

    private static bool IsTripCheckoutConfirming(Payment payment, DateTime liveSince, DateTime verifyingSince) =>
        (payment.IsSuccess == true && (payment.GatewayStatus is GatewaySuccessStatus or "WALLET_APPROVED")) ||
        (payment.IsSuccess == null &&
            (payment.GatewayStatus == PaymentAttemptRules.TransferBankPending && payment.CreateDate >= liveSince ||
             (payment.GatewayStatus is PaymentAttemptRules.VerifyingGatewayStatus or PaymentAttemptRules.TransferVerifyingPending) &&
             payment.TransferVerificationStartedAt >= verifyingSince));

    private static TripCheckoutStatus MapTripCheckoutStatus(Payment payment, Guid checkoutId) =>
        MapTripCheckoutStatus(payment, checkoutId, DateTime.Now - PaymentAttemptRules.PendingAttemptLifetime,
            DateTime.UtcNow - PaymentAttemptRules.TransferVerifyLease);

    private static TripCheckoutStatus MapTripCheckoutStatus(Payment payment, Guid checkoutId, DateTime liveSince, DateTime verifyingSince)
    {
        var status = payment.AppliedDate.HasValue ? "applied" : payment.GatewayStatus switch
        {
            RefundedToWalletStatus => "refundedToWallet",
            ReversedStatus => "reversedToCard",
            ReversingStatus or ReverseUnknownStatus => "refundPending",
            _ when payment.TripCheckoutSupersededAt.HasValue => payment.IsSuccess == true ? "refundPending" : "superseded",
            _ when payment.IsSuccess == false => "failed",
            _ when IsTripCheckoutConfirming(payment, liveSince, verifyingSince) => "processing",
            _ when payment.CreateDate < liveSince => "expired",
            _ when !string.IsNullOrWhiteSpace(payment.PaymentUrl) => "awaitingPayment",
            _ => "processing"
        };
        return new(checkoutId, payment.Id, payment.PaymentCode, status, status == "applied" ? payment.TripId : null,
            payment.GrossAmount, payment.WalletAmount, payment.RebateAmount, payment.Amount,
            status == "awaitingPayment" ? payment.PaymentUrl : null, status == "awaitingPayment" && payment.PaymentIsLink);
    }

    private static Guid GetTripCheckoutId(Payment payment)
    {
        var callbackId = payment.CallBackId ?? string.Empty;
        Guid.TryParseExact(callbackId[(callbackId.LastIndexOf(':') + 1)..], "D", out var checkoutId);
        return checkoutId;
    }

    private static string TripCheckoutTarget(long userId, Guid checkoutId) => FormattableString.Invariant($"{userId}:{checkoutId:D}");
    private static string TripCheckoutLock(long userId) => FormattableString.Invariant($"trip-checkout:{userId}");
}
