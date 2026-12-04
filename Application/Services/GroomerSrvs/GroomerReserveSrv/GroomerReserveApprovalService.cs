using Application.Common.Dto.Result;
using Application.Services.ReservationCancellationSrv;
using Application.Common.Enumerable.Code;
using Application.Services.GroomerSrvs.GroomerReserveSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Entities.Entities.GroomerField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.GroomerSrvs.GroomerReserveSrv
{
    /// <summary>تأیید/رد توسط آرایشگاه، لغو توسط کاربر یا ادمین، و لغو خودکار رزروهای بی‌پاسخ؛ با ثبت اتمی درخواست بازپرداخت؛ واریز کیف پول فقط پس از تأیید ادمین.</summary>
    public class GroomerReserveApprovalService : IGroomerReserveApprovalService
    {
        private readonly IDataBaseContext _context;
        private readonly IWalletService _walletService;
        private readonly IGroomerNotifier _notifier;
        private readonly ILogger<GroomerReserveApprovalService> _logger;
        private readonly Application.Services.TripSrv.TripSrv.Iface.ITripService _tripService;

        public GroomerReserveApprovalService(
            IDataBaseContext context,
            IWalletService walletService,
            IGroomerNotifier notifier,
            ILogger<GroomerReserveApprovalService> logger,
            Application.Services.TripSrv.TripSrv.Iface.ITripService tripService = null)
        {
            _tripService = tripService;
            _context = context;
            _walletService = walletService;
            _notifier = notifier;
            _logger = logger;
        }

        public async Task<BaseResultDto> ApproveAsync(long reserveId, long? ownerUserId, CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await ReservationCancellationCases.LockAsync(_context, "groomer", reserveId, cancellationToken);
            var reserve = await LoadAsync(reserveId, cancellationToken);
            var check = CheckDecidable(reserve, ownerUserId);
            if (check != null)
                return check;
            if (await ReservationCancellationCases.Open(_context, "groomer", reserveId).AnyAsync(cancellationToken))
                return new(false, "درخواست لغو در انتظار بررسی مدیر است.");

            var now = DateTime.Now;
            if (GroomerReserveRules.IsOverdue(reserve.OwnerDecision, reserve.OwnerApprovalDeadline, now))
                return new(false, "مهلت تأیید این رزرو به پایان رسیده است.");

            reserve.OwnerDecision = (int)GroomerReserveOwnerDecisionEnum.Approved;
            reserve.OwnerDecisionDate = now;
            reserve.OwnerDecisionReason = null;
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            await _notifier.ReserveApprovedAsync(reserve.Id);
            return new BaseResultDto(true, Resource.Notification.GroomerReserveApprovedSuccessfully);
        }

        public async Task<BaseResultDto> RejectAsync(long reserveId, string reason, long? ownerUserId, CancellationToken cancellationToken = default)
        {
            reason = reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason))
                return new BaseResultDto(false, Resource.Notification.GroomerReserveRejectReasonRequired);
            return await CancelWithRefundAsync(reserveId, ownerUserId, GroomerReserveOwnerDecisionEnum.Rejected, reason, cancellationToken);
        }

        public async Task ExpireOverdueAsync(CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;
            var pending = (int)GroomerReserveOwnerDecisionEnum.Pending;
            var ids = await _context.GroomerReserves.AsNoTracking()
                .Where(r => r.OwnerDecision == pending && r.IsReserved && !r.IsCancel
                            && !_context.ReservationCancellationRequests.Any(c => c.Kind == "groomer" && c.ReserveId == r.Id && c.Status == ReservationCancellationCases.Pending)
                            && r.OwnerApprovalDeadline != null && r.OwnerApprovalDeadline <= now)
                .OrderBy(r => r.OwnerApprovalDeadline)
                .Select(r => r.Id)
                .Take(100)
                .ToListAsync(cancellationToken);
            foreach (var id in ids)
            {
                try
                {
                    var result = await CancelWithRefundAsync(id, null, GroomerReserveOwnerDecisionEnum.Expired,
                        Resource.Notification.GroomerReserveExpiredReason, cancellationToken);
                    if (!result.IsSuccess)
                        _logger.LogWarning("Expiring groomer reserve {ReserveId} failed: {Message}", id, result.Messages?.FirstOrDefault()?.Item1);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Expiring groomer reserve {ReserveId} failed.", id);
                }
            }
        }

        public async Task<BaseResultDto> CancelByBookerAsync(long reserveId, long bookerId, CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await ReservationCancellationCases.LockAsync(_context, "groomer", reserveId, cancellationToken);
            var reserve = await LoadAsync(reserveId, cancellationToken);
            if (reserve == null || reserve.BookerId != bookerId)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            }
            var now = DateTime.Now;
            if (reserve.IsCancel || reserve.Status == (int)GroomerReserveStatusEnum.Complete || (reserve.IsReserved && reserve.DoDate <= now))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.GroomerReserveCannotCancel);
            }

            // پرداخت‌نشده: فقط بسته می‌شود. پرداخت‌شده: اگر هنوز منتظر تأیید آرایشگاه است یا در مهلت لغو رایگان است، کل مبلغ برمی‌گردد.
            var refund = reserve.IsReserved &&
                         (GroomerReserveRules.IsPending(reserve.OwnerDecision) || GroomerReserveRules.IsRefundableCancel(now, reserve.DoDate, reserve.RescheduleCount));
            ApplyCancel(reserve, now, null, byBooker: true);
            await ReservationCancellationCases.CloseForCancellationAsync(_context, "groomer", reserveId, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);

            if (refund && !await RefundAsync(reserve, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.GroomerReserveRefundFailed);
            }
            await transaction.CommitAsync(cancellationToken);
            await SafeAsync(() => _tripService?.CancelLinkedTripForGroomerReserveAsync(reserve.Id) ?? Task.CompletedTask, reserve.Id, "linked trip cancel");

            if (reserve.IsReserved)
                await _notifier.ReserveCancelledByBookerAsync(reserve.Id);
            return new BaseResultDto(true, refund && reserve.PaymentPrice > 0
                ? "رزرو لغو شد و درخواست بازپرداخت برای بررسی ادمین ثبت شد."
                : Resource.Notification.GroomerReserveCancelledNoRefund);
        }

        public async Task<BaseResultDto> CancelByAdminAsync(long reserveId, string reason, bool refund, CancellationToken cancellationToken = default, CancellationApproval approval = null)
        {
            reason = reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason))
                return new BaseResultDto(false, Resource.Notification.PleaseEnterCancelDetail);

            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await ReservationCancellationCases.LockAsync(_context, "groomer", reserveId, cancellationToken);
            if (approval != null)
            {
                var result = await ReservationCancellationCases.PrepareApprovalAsync(_context, "groomer", reserveId, approval, cancellationToken);
                if (result != null) return result;
            }
            var reserve = await LoadAsync(reserveId, cancellationToken);
            if (reserve == null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            }
            if (reserve.IsCancel || reserve.Status == (int)GroomerReserveStatusEnum.Complete)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.GroomerReserveCannotCancel);
            }

            ApplyCancel(reserve, DateTime.Now, reason, byBooker: false);
            if (approval == null)
                await ReservationCancellationCases.CloseForCancellationAsync(_context, "groomer", reserveId, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            if (refund && reserve.IsReserved && !await RefundAsync(reserve, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.GroomerReserveRefundFailed);
            }
            await transaction.CommitAsync(cancellationToken);
            await SafeAsync(() => _tripService?.CancelLinkedTripForGroomerReserveAsync(reserve.Id) ?? Task.CompletedTask, reserve.Id, "linked trip cancel");
            if (reserve.IsReserved)
                await _notifier.ReserveCancelledByAdminAsync(reserve.Id, reason);
            return new BaseResultDto(true, Resource.Notification.Success);
        }

        // ------------------------------------------------------------------ داخلی

        // لغو + برگشت کل مبلغ پرداخت‌شده در یک تراکنش؛ اگر درخواست بازپرداخت ثبت نشد، لغو هم نمی‌شود.
        private async Task<BaseResultDto> CancelWithRefundAsync(
            long reserveId, long? ownerUserId, GroomerReserveOwnerDecisionEnum decision, string reason, CancellationToken ct)
        {
            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await ReservationCancellationCases.LockAsync(_context, "groomer", reserveId, ct);
            if (decision == GroomerReserveOwnerDecisionEnum.Expired &&
                await ReservationCancellationCases.Open(_context, "groomer", reserveId).AnyAsync(ct))
                return new(true);
            var reserve = await LoadAsync(reserveId, ct);
            var check = CheckDecidable(reserve, ownerUserId);
            if (check != null)
            {
                await transaction.RollbackAsync(ct);
                return check;
            }

            var now = DateTime.Now;
            // An expiry job may have selected this reservation before an admin extended it.
            if (decision == GroomerReserveOwnerDecisionEnum.Expired &&
                (!reserve.OwnerApprovalDeadline.HasValue || reserve.OwnerApprovalDeadline.Value > now))
                return new BaseResultDto(false, "مهلت پاسخ این رزرو هنوز تمام نشده است.");
            reserve.OwnerDecision = (int)decision;
            reserve.OwnerDecisionDate = now;
            reserve.OwnerDecisionReason = reason;
            ApplyCancel(reserve, now, reason, byBooker: false);
            await ReservationCancellationCases.CloseForCancellationAsync(_context, "groomer", reserveId, ct);
            await _context.SaveChangesAsync(ct);
            if (!await RefundAsync(reserve, ct))
            {
                await transaction.RollbackAsync(ct);
                return new BaseResultDto(false, Resource.Notification.GroomerReserveRefundFailed);
            }
            await transaction.CommitAsync(ct);
            await SafeAsync(() => _tripService?.CancelLinkedTripForGroomerReserveAsync(reserve.Id) ?? Task.CompletedTask, reserve.Id, "linked trip cancel");

            if (decision == GroomerReserveOwnerDecisionEnum.Rejected)
                await _notifier.ReserveRejectedAsync(reserve.Id, reason);
            else
                await _notifier.ReserveExpiredAsync(reserve.Id);
            return new BaseResultDto(true, reserve.PaymentPrice > 0
                ? "رزرو لغو شد و درخواست بازپرداخت برای بررسی ادمین ثبت شد." : "رزرو لغو شد.");
        }

        private static void ApplyCancel(GroomerReserve reserve, DateTime now, string reason, bool byBooker)
        {
            reserve.IsCancel = true;
            reserve.CancelDate = now;
            reserve.CancelDetail = reason;
            reserve.CancelledByBooker = byBooker;
        }

        // ثبت درخواست بازپرداخت کل مبلغ پرداخت‌شده؛ کلید دفتر (Name) یکتاست پس اجرای دوباره (تلاش مجدد/ریس) پول را دوباره برنمی‌گرداند.
        private async Task<bool> RefundAsync(GroomerReserve reserve, CancellationToken ct)
        {
            var dueAt = (DateTime?)reserve.DoDate;
            var elapsed = dueAt.HasValue ? Math.Max(0, (DateTime.Now - dueAt.Value).TotalMinutes) : 0;
            var responseDelay = reserve.OwnerApprovalDeadline.HasValue ? Math.Max(0, (DateTime.Now - reserve.OwnerApprovalDeadline.Value).TotalMinutes) : 0;
            var reason = $"درخواست بازپرداخت لغو/رد رزرو آرایشگاه؛ علت: {reserve.CancelDetail ?? reserve.OwnerDecisionReason ?? "لغو مشتری"}؛ دقیقه پس از زمان رزرو: {elapsed:N0}؛ تأخیر از مهلت پاسخ: {responseDelay:N0} دقیقه";
            return await new Application.Services.ReservationReviewSrv.ReservationRefundService(_context).QueueAsync(
                "groomer", reserve.Id, reserve.BookerId,
                await new Application.Services.ReservationTransferSrv.TransferSettlementService(_context)
                    .CancellationBaseAsync("groomer", reserve.Id, reserve.PaymentPrice, true, ct),
                GroomerReserveRules.RefundLedgerName(reserve.Id), reason, dueAt, ct);
        }

        private Task<GroomerReserve> LoadAsync(long reserveId, CancellationToken ct) =>
            _context.GroomerReserves
                .Include(r => r.Groomer)
                .Include(r => r.UserPet)
                .AsTracking()
                .FirstOrDefaultAsync(r => r.Id == reserveId, ct);

        private static BaseResultDto CheckDecidable(GroomerReserve reserve, long? ownerUserId)
        {
            if (reserve == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (ownerUserId.HasValue && reserve.Groomer?.OwnerId != ownerUserId.Value)
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            if (!GroomerReserveRules.CanDecide(reserve.IsReserved, reserve.IsCancel, reserve.OwnerDecision))
                return new BaseResultDto(false, Resource.Notification.GroomerReserveApprovalNotPending);
            return null;
        }

        private async Task SafeAsync(Func<Task> action, long reserveId, string name)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Post-commit action {Action} failed for groomer reserve {ReserveId}.", name, reserveId);
            }
        }
    }
}
