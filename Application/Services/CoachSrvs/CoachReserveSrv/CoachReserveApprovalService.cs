using Application.Common.Dto.Result;
using Application.Services.ReservationCancellationSrv;
using Application.Common.Enumerable.Code;
using Application.Services.CoachSrvs.CoachReserveSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Entities.Entities.CoachField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.CoachSrvs.CoachReserveSrv
{
    /// <summary>تأیید/رد توسط مربی، لغو توسط کاربر یا ادمین، و لغو خودکار رزروهای بی‌پاسخ؛ با ثبت اتمی درخواست بازپرداخت؛ واریز کیف پول فقط پس از تأیید ادمین.</summary>
    public class CoachReserveApprovalService : ICoachReserveApprovalService
    {
        private readonly IDataBaseContext _context;
        private readonly IWalletService _walletService;
        private readonly ICoachNotifier _notifier;
        private readonly ILogger<CoachReserveApprovalService> _logger;
        private readonly Application.Services.TripSrv.TripSrv.Iface.ITripService _tripService;

        public CoachReserveApprovalService(
            IDataBaseContext context,
            IWalletService walletService,
            ICoachNotifier notifier,
            ILogger<CoachReserveApprovalService> logger,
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
            await ReservationCancellationCases.LockAsync(_context, "coach", reserveId, cancellationToken);
            var reserve = await LoadAsync(reserveId, cancellationToken);
            var check = CheckDecidable(reserve, ownerUserId);
            if (check != null)
                return check;
            if (await ReservationCancellationCases.Open(_context, "coach", reserveId).AnyAsync(cancellationToken))
                return new(false, "درخواست لغو در انتظار بررسی مدیر است.");

            var now = DateTime.Now;
            if (CoachReserveRules.IsOverdue(reserve.OwnerDecision, reserve.OwnerApprovalDeadline, now))
                return new(false, "مهلت تأیید این رزرو به پایان رسیده است.");
            if (reserve.Mode == (int)CoachServiceModeEnum.Online)
                await Application.Services.ReservationTransferSrv.TransferOnlineReminders.QueueOnApprovalAsync(_context, "coach", reserveId, now, cancellationToken);

            reserve.OwnerDecision = (int)CoachReserveOwnerDecisionEnum.Approved;
            reserve.OwnerDecisionDate = now;
            reserve.OwnerDecisionReason = null;
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            await _notifier.ReserveApprovedAsync(reserve.Id);
            return new BaseResultDto(true, Resource.Notification.CoachReserveApprovedSuccessfully);
        }

        public async Task<BaseResultDto> RejectAsync(long reserveId, string reason, long? ownerUserId, CancellationToken cancellationToken = default)
        {
            reason = reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason))
                return new BaseResultDto(false, Resource.Notification.CoachReserveRejectReasonRequired);
            return await CancelWithRefundAsync(reserveId, ownerUserId, CoachReserveOwnerDecisionEnum.Rejected, reason, cancellationToken);
        }

        public async Task ExpireOverdueAsync(CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;
            var pending = (int)CoachReserveOwnerDecisionEnum.Pending;
            var ids = await _context.CoachReserves.AsNoTracking()
                .Where(r => r.OwnerDecision == pending && r.IsReserved && !r.IsCancel
                            && !_context.ReservationCancellationRequests.Any(c => c.Kind == "coach" && c.ReserveId == r.Id && c.Status == ReservationCancellationCases.Pending)
                            && r.OwnerApprovalDeadline != null && r.OwnerApprovalDeadline <= now)
                .OrderBy(r => r.OwnerApprovalDeadline)
                .Select(r => r.Id)
                .Take(100)
                .ToListAsync(cancellationToken);
            foreach (var id in ids)
            {
                try
                {
                    var result = await CancelWithRefundAsync(id, null, CoachReserveOwnerDecisionEnum.Expired,
                        Resource.Notification.CoachReserveExpiredReason, cancellationToken);
                    if (!result.IsSuccess)
                        _logger.LogWarning("Expiring coach reserve {ReserveId} failed: {Message}", id, result.Messages?.FirstOrDefault()?.Item1);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Expiring coach reserve {ReserveId} failed.", id);
                }
            }
        }

        public async Task<BaseResultDto> CancelByBookerAsync(long reserveId, long bookerId, CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await ReservationCancellationCases.LockAsync(_context, "coach", reserveId, cancellationToken);
            var reserve = await LoadAsync(reserveId, cancellationToken);
            if (reserve == null || reserve.BookerId != bookerId)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            }
            var now = DateTime.Now;
            if (reserve.IsCancel || reserve.Status == (int)CoachReserveStatusEnum.Complete || (reserve.IsReserved && reserve.DoDate <= now))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.CoachReserveCannotCancel);
            }

            // پرداخت‌نشده: فقط بسته می‌شود. پرداخت‌شده: اگر هنوز منتظر تأیید مربی است یا در مهلت لغو رایگان است، کل مبلغ برمی‌گردد.
            var refund = reserve.IsReserved &&
                         (CoachReserveRules.IsPending(reserve.OwnerDecision) || CoachReserveRules.IsRefundableCancel(now, reserve.DoDate, reserve.DailyPrice.HasValue, reserve.RescheduleCount));
            ApplyCancel(reserve, now, null, byBooker: true);
            await ReservationCancellationCases.CloseForCancellationAsync(_context, "coach", reserveId, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);

            if (refund && !await RefundAsync(reserve, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.CoachReserveRefundFailed);
            }
            await transaction.CommitAsync(cancellationToken);
            await SafeAsync(() => _tripService?.CancelLinkedTripForCoachReserveAsync(reserve.Id) ?? Task.CompletedTask, reserve.Id, "linked trip cancel");
            await SafeAsync(() => Application.Services.CoachSrvs.CoachReserveReminders.RemoveAsync(_context, reserve.Id), reserve.Id, "reminders remove");

            if (reserve.IsReserved)
                await _notifier.ReserveCancelledByBookerAsync(reserve.Id);
            return new BaseResultDto(true, refund && reserve.PaymentPrice > 0
                ? "رزرو لغو شد و درخواست بازپرداخت برای بررسی ادمین ثبت شد."
                : Resource.Notification.CoachReserveCancelledNoRefund);
        }

        public Task<BaseResultDto> CancelByAdminAsync(long reserveId, string reason, bool refund, CancellationToken cancellationToken = default, CancellationApproval approval = null)
            => CancelByVenueAsync(reserveId, reason, refund, null, cancellationToken, approval);

        public Task<BaseResultDto> CancelByOwnerAsync(long reserveId, string reason, long ownerUserId, CancellationToken cancellationToken = default)
            => ownerUserId <= 0
                ? Task.FromResult(new BaseResultDto(false, Resource.Notification.AccessDenied))
                : CancelByVenueAsync(reserveId, reason, true, ownerUserId, cancellationToken);

        private async Task<BaseResultDto> CancelByVenueAsync(long reserveId, string reason, bool refund, long? ownerUserId, CancellationToken cancellationToken, CancellationApproval approval = null)
        {
            reason = reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason))
                return new BaseResultDto(false, Resource.Notification.PleaseEnterCancelDetail);

            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await ReservationCancellationCases.LockAsync(_context, "coach", reserveId, cancellationToken);
            if (approval != null)
            {
                var result = await ReservationCancellationCases.PrepareApprovalAsync(_context, "coach", reserveId, approval, cancellationToken);
                if (result != null) return result;
            }
            var reserve = await LoadAsync(reserveId, cancellationToken);
            if (reserve == null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            }
            if (ownerUserId.HasValue && reserve.Coach?.OwnerId != ownerUserId.Value)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            }
            if (ownerUserId.HasValue && (!reserve.IsReserved || reserve.Permitted || reserve.DoneDate.HasValue))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.CoachReserveCannotCancel);
            }
            if (reserve.IsCancel || reserve.Status == (int)CoachReserveStatusEnum.Complete)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.CoachReserveCannotCancel);
            }

            var now = DateTime.Now;
            if (ownerUserId.HasValue)
            {
                reserve.OwnerDecision = (int)CoachReserveOwnerDecisionEnum.Rejected;
                reserve.OwnerDecisionDate = now;
                reserve.OwnerDecisionReason = reason;
            }
            ApplyCancel(reserve, now, reason, byBooker: false);
            if (approval == null)
                await ReservationCancellationCases.CloseForCancellationAsync(_context, "coach", reserveId, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            if (refund && reserve.IsReserved && !await RefundAsync(reserve, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.CoachReserveRefundFailed);
            }
            await transaction.CommitAsync(cancellationToken);
            await SafeAsync(() => _tripService?.CancelLinkedTripForCoachReserveAsync(reserve.Id) ?? Task.CompletedTask, reserve.Id, "linked trip cancel");
            await SafeAsync(() => Application.Services.CoachSrvs.CoachReserveReminders.RemoveAsync(_context, reserve.Id), reserve.Id, "reminders remove");
            if (reserve.IsReserved)
            {
                if (ownerUserId.HasValue)
                    await _notifier.ReserveRejectedAsync(reserve.Id, reason);
                else
                    await _notifier.ReserveCancelledByAdminAsync(reserve.Id, reason);
            }
            if (ownerUserId.HasValue)
                return new BaseResultDto(true, reserve.PaymentPrice > 0
                    ? "رزرو لغو شد و درخواست بازپرداخت برای بررسی ادمین ثبت شد." : "رزرو لغو شد.");
            return new BaseResultDto(true, Resource.Notification.Success);
        }

        // ------------------------------------------------------------------ داخلی

        // لغو + برگشت کل مبلغ پرداخت‌شده در یک تراکنش؛ اگر درخواست بازپرداخت ثبت نشد، لغو هم نمی‌شود.
        private async Task<BaseResultDto> CancelWithRefundAsync(
            long reserveId, long? ownerUserId, CoachReserveOwnerDecisionEnum decision, string reason, CancellationToken ct)
        {
            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await ReservationCancellationCases.LockAsync(_context, "coach", reserveId, ct);
            if (decision == CoachReserveOwnerDecisionEnum.Expired &&
                await ReservationCancellationCases.Open(_context, "coach", reserveId).AnyAsync(ct))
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
            if (decision == CoachReserveOwnerDecisionEnum.Expired &&
                (!reserve.OwnerApprovalDeadline.HasValue || reserve.OwnerApprovalDeadline.Value > now))
                return new BaseResultDto(false, "مهلت پاسخ این رزرو هنوز تمام نشده است.");
            reserve.OwnerDecision = (int)decision;
            reserve.OwnerDecisionDate = now;
            reserve.OwnerDecisionReason = reason;
            ApplyCancel(reserve, now, reason, byBooker: false);
            await ReservationCancellationCases.CloseForCancellationAsync(_context, "coach", reserveId, ct);
            await _context.SaveChangesAsync(ct);
            if (!await RefundAsync(reserve, ct))
            {
                await transaction.RollbackAsync(ct);
                return new BaseResultDto(false, Resource.Notification.CoachReserveRefundFailed);
            }
            await transaction.CommitAsync(ct);
            await SafeAsync(() => _tripService?.CancelLinkedTripForCoachReserveAsync(reserve.Id) ?? Task.CompletedTask, reserve.Id, "linked trip cancel");
            await SafeAsync(() => Application.Services.CoachSrvs.CoachReserveReminders.RemoveAsync(_context, reserve.Id), reserve.Id, "reminders remove");

            if (decision == CoachReserveOwnerDecisionEnum.Rejected)
                await _notifier.ReserveRejectedAsync(reserve.Id, reason);
            else
                await _notifier.ReserveExpiredAsync(reserve.Id);
            return new BaseResultDto(true, reserve.PaymentPrice > 0
                ? "رزرو لغو شد و درخواست بازپرداخت برای بررسی ادمین ثبت شد." : "رزرو لغو شد.");
        }

        private static void ApplyCancel(CoachReserve reserve, DateTime now, string reason, bool byBooker)
        {
            reserve.IsCancel = true;
            reserve.CancelDate = now;
            reserve.CancelDetail = reason;
            reserve.CancelledByBooker = byBooker;
        }

        // ثبت درخواست بازپرداخت کل مبلغ پرداخت‌شده؛ کلید دفتر (Name) یکتاست پس اجرای دوباره (تلاش مجدد/ریس) پول را دوباره برنمی‌گرداند.
        private async Task<bool> RefundAsync(CoachReserve reserve, CancellationToken ct)
        {
            var dueAt = (DateTime?)reserve.DoDate;
            var elapsed = dueAt.HasValue ? Math.Max(0, (DateTime.Now - dueAt.Value).TotalMinutes) : 0;
            var responseDelay = reserve.OwnerApprovalDeadline.HasValue ? Math.Max(0, (DateTime.Now - reserve.OwnerApprovalDeadline.Value).TotalMinutes) : 0;
            var reason = $"درخواست بازپرداخت لغو/رد رزرو مربی؛ علت: {reserve.CancelDetail ?? reserve.OwnerDecisionReason ?? "لغو مشتری"}؛ دقیقه پس از زمان رزرو: {elapsed:N0}؛ تأخیر از مهلت پاسخ: {responseDelay:N0} دقیقه";
            return await new Application.Services.ReservationReviewSrv.ReservationRefundService(_context).QueueAsync(
                "coach", reserve.Id, reserve.BookerId,
                await new Application.Services.ReservationTransferSrv.TransferSettlementService(_context)
                    .CancellationBaseAsync("coach", reserve.Id, reserve.PaymentPrice, true, ct),
                CoachReserveRules.RefundLedgerName(reserve.Id), reason, dueAt, ct);
        }

        private Task<CoachReserve> LoadAsync(long reserveId, CancellationToken ct) =>
            _context.CoachReserves
                .Include(r => r.Coach)
                .Include(r => r.UserPet)
                .AsTracking()
                .FirstOrDefaultAsync(r => r.Id == reserveId, ct);

        private static BaseResultDto CheckDecidable(CoachReserve reserve, long? ownerUserId)
        {
            if (reserve == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (ownerUserId.HasValue && reserve.Coach?.OwnerId != ownerUserId.Value)
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            if (!CoachReserveRules.CanDecide(reserve.IsReserved, reserve.IsCancel, reserve.OwnerDecision))
                return new BaseResultDto(false, Resource.Notification.CoachReserveApprovalNotPending);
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
                _logger.LogError(ex, "Post-commit action {Action} failed for coach reserve {ReserveId}.", name, reserveId);
            }
        }
    }
}
