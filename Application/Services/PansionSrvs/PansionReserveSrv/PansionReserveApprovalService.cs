using Application.Common.Dto.Result;
using Application.Services.ReservationCancellationSrv;
using Application.Common.Enumerable.Code;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.PansionSrvs.PansionReserveSrv.Iface;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Application.Services.TripSrv.TripSrv.Iface;
using Entities.Entities.PansionField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionReserveSrv
{
    public class PansionReserveApprovalService : IPansionReserveApprovalService
    {
        private readonly IDataBaseContext _context;
        private readonly IWalletService _walletService;
        private readonly IPushNotificationService _pushService;
        private readonly IClubPointIntegrationService _clubPoints;
        private readonly ITripService _tripService;
        private readonly ILogger<PansionReserveApprovalService> _logger;

        public PansionReserveApprovalService(
            IDataBaseContext context,
            IWalletService walletService,
            IPushNotificationService pushService,
            IClubPointIntegrationService clubPoints,
            ITripService tripService,
            ILogger<PansionReserveApprovalService> logger)
        {
            _context = context;
            _walletService = walletService;
            _pushService = pushService;
            _clubPoints = clubPoints;
            _tripService = tripService;
            _logger = logger;
        }

        public async Task<BaseResultDto> ApproveAsync(long reserveId, long? ownerUserId, CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await ReservationCancellationCases.LockAsync(_context, "pansion", reserveId, cancellationToken);
            var reserve = await LoadAsync(reserveId, cancellationToken);
            var check = await CheckAsync(reserve, ownerUserId, cancellationToken);
            if (check != null)
                return check;
            if (await ReservationCancellationCases.Open(_context, "pansion", reserveId).AnyAsync(cancellationToken))
                return new(false, "درخواست لغو در انتظار بررسی مدیر است.");
            // مهلت گذشته: تأیید پذیرفته نمی‌شود (job انقضا رزرو را لغو و پول را برمی‌گرداند)؛ رد هنوز مجاز است.
            if (PansionReserveApprovalRules.IsOverdue(reserve.OwnerDecision, reserve.OwnerApprovalDeadline, DateTime.Now))
                return new BaseResultDto(false, Resource.Notification.PansionReserveApprovalDeadlinePassed);

            reserve.OwnerDecision = (int)PansionReserveOwnerDecisionEnum.Approved;
            reserve.OwnerDecisionDate = DateTime.Now;
            reserve.OwnerDecisionReason = null;
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            await SafeAsync(() => _pushService.SendPushAsync(
                PushTypeEnum.PushPansionReserveApproved, reserve.BookerId,
                token1: reserve.Pansion?.Name, token2: reserve.UserPet?.Name, token3: reserve.Id.ToString()),
                reserve.Id, "approved push");

            return new BaseResultDto(true, Resource.Notification.PansionReserveApprovedSuccessfully);
        }

        public async Task<BaseResultDto> RejectAsync(long reserveId, string reason, long? ownerUserId, CancellationToken cancellationToken = default)
        {
            reason = reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason))
                return new BaseResultDto(false, Resource.Notification.PansionReserveRejectReasonRequired);

            return await CancelWithRefundAsync(reserveId, ownerUserId, PansionReserveOwnerDecisionEnum.Rejected, reason, cancellationToken);
        }

        public async Task<BaseResultDto> CancelByOwnerAsync(long reserveId, string reason, long? ownerUserId, CancellationToken cancellationToken = default, CancellationApproval approval = null)
        {
            reason = reason?.Trim();
            if (string.IsNullOrWhiteSpace(reason))
                return new BaseResultDto(false, Resource.Notification.PansionReserveCancelReasonRequired);

            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await ReservationCancellationCases.LockAsync(_context, "pansion", reserveId, cancellationToken);
            if (approval != null)
            {
                var result = await ReservationCancellationCases.PrepareApprovalAsync(_context, "pansion", reserveId, approval, cancellationToken);
                if (result != null) return result;
            }

            var reserve = await LoadAsync(reserveId, cancellationToken);
            if (reserve == null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            }
            if (ownerUserId.HasValue && !await IsOwnerAsync(reserve.PansionId, ownerUserId.Value, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            }
            // منتظر پاسخ از مسیر «رد» می‌رود؛ این مسیر برای تأییدشده/بدون‌نیاز‌به‌تأیید و تکمیل‌نشده است
            if (!reserve.IsReserved || reserve.IsCancel ||
                reserve.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete ||
                (approval == null && !PansionReserveApprovalRules.CanComplete(reserve.OwnerDecision)))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.PansionReserveCannotBeCancelledByOwner);
            }

            var now = DateTime.Now;
            reserve.IsCancel = true;
            reserve.CancelDate = now;
            reserve.CancelDetail = reason;
            reserve.OwnerDecisionReason = reason;
            if (approval == null)
                await ReservationCancellationCases.CloseForCancellationAsync(_context, "pansion", reserveId, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);

            if (!await RefundAsync(reserve, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BaseResultDto(false, Resource.Notification.PansionReserveRefundFailed);
            }
            await transaction.CommitAsync(cancellationToken);

            await SafeAsync(() => _clubPoints.PansionReserveReversedAsync(reserve.BookerId, reserve.Id, cancellationToken), reserve.Id, "club points reversal");
            await SafeAsync(() => _tripService.CancelLinkedTripForPansionReserveAsync(reserve.Id), reserve.Id, "linked trip cancel");
            await SafeAsync(() => _pushService.SendPushAsync(PushTypeEnum.PushPansionReserveRejected, reserve.BookerId,
                token1: reserve.Pansion?.Name, token2: reason, token3: reserve.Id.ToString()), reserve.Id, "owner cancel push");

            return new BaseResultDto(true, reserve.PaymentPrice > 0
                ? "رزرو لغو شد و درخواست بازپرداخت برای بررسی ادمین ثبت شد." : "رزرو لغو شد.");
        }

        public async Task ExpireOverdueAsync(CancellationToken cancellationToken = default)
        {
            var now = DateTime.Now;
            var pending = (int)PansionReserveOwnerDecisionEnum.Pending;
            var ids = await _context.PansionReserves.AsNoTracking()
                .Where(r => r.OwnerDecision == pending && r.IsReserved && !r.IsCancel
                            && !_context.ReservationCancellationRequests.Any(c => c.Kind == "pansion" && c.ReserveId == r.Id && c.Status == ReservationCancellationCases.Pending)
                            && r.OwnerApprovalDeadline != null && r.OwnerApprovalDeadline <= now)
                .Select(r => r.Id)
                .Take(100)
                .ToListAsync(cancellationToken);

            foreach (var id in ids)
            {
                try
                {
                    var result = await CancelWithRefundAsync(id, null, PansionReserveOwnerDecisionEnum.Expired,
                        Resource.Notification.PansionReserveExpiredReason, cancellationToken);
                    if (!result.IsSuccess)
                        _logger.LogWarning("Expiring pansion reserve {ReserveId} failed: {Message}", id, result.Messages?.FirstOrDefault()?.Item1);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Expiring pansion reserve {ReserveId} failed.", id);
                }
            }
        }

        // لغو رزرو + ثبت درخواست بازپرداخت کل مبلغ پرداخت‌شده کاربر (در یک تراکنش؛ اگر درخواست بازپرداخت ثبت نشد، لغو هم نمی‌شود)
        private async Task<BaseResultDto> CancelWithRefundAsync(
            long reserveId, long? ownerUserId, PansionReserveOwnerDecisionEnum decision, string reason, CancellationToken ct)
        {
            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            await ReservationCancellationCases.LockAsync(_context, "pansion", reserveId, ct);
            if (decision == PansionReserveOwnerDecisionEnum.Expired &&
                await ReservationCancellationCases.Open(_context, "pansion", reserveId).AnyAsync(ct))
                return new(true);

            var reserve = await LoadAsync(reserveId, ct);
            var check = await CheckAsync(reserve, ownerUserId, ct);
            if (check != null)
            {
                await transaction.RollbackAsync(ct);
                return check;
            }

            var now = DateTime.Now;
            // An expiry job may have selected this reservation before an admin extended it.
            if (decision == PansionReserveOwnerDecisionEnum.Expired &&
                (!reserve.OwnerApprovalDeadline.HasValue || reserve.OwnerApprovalDeadline.Value > now))
                return new BaseResultDto(false, "مهلت پاسخ این رزرو هنوز تمام نشده است.");
            reserve.OwnerDecision = (int)decision;
            reserve.OwnerDecisionDate = now;
            reserve.OwnerDecisionReason = reason;
            reserve.IsCancel = true;
            reserve.CancelDate = now;
            reserve.CancelDetail = reason;
            await ReservationCancellationCases.CloseForCancellationAsync(_context, "pansion", reserveId, ct);
            await _context.SaveChangesAsync(ct);

            if (!await RefundAsync(reserve, ct))
            {
                await transaction.RollbackAsync(ct);
                return new BaseResultDto(false, Resource.Notification.PansionReserveRefundFailed);
            }

            await transaction.CommitAsync(ct);

            await SafeAsync(() => _clubPoints.PansionReserveReversedAsync(reserve.BookerId, reserve.Id, ct), reserve.Id, "club points reversal");
            await SafeAsync(() => _tripService.CancelLinkedTripForPansionReserveAsync(reserve.Id), reserve.Id, "linked trip cancel");

            var pansionName = reserve.Pansion?.Name;
            await SafeAsync(() => decision == PansionReserveOwnerDecisionEnum.Rejected
                ? _pushService.SendPushAsync(PushTypeEnum.PushPansionReserveRejected, reserve.BookerId,
                    token1: pansionName, token2: reason, token3: reserve.Id.ToString())
                : _pushService.SendPushAsync(PushTypeEnum.PushPansionReserveExpired, reserve.BookerId,
                    token1: pansionName, token3: reserve.Id.ToString()),
                reserve.Id, "cancel push");

            return new BaseResultDto(true, reserve.PaymentPrice > 0
                ? "رزرو لغو شد و درخواست بازپرداخت برای بررسی ادمین ثبت شد." : "رزرو لغو شد.");
        }

        private async Task<bool> RefundAsync(PansionReserve reserve, CancellationToken ct)
        {
            var dueAt = reserve.FromDate ?? reserve.SchoolCreateDate;
            if (reserve.SchoolCreateDate.HasValue && TimeSpan.TryParse(reserve.StartTime, out var start))
                dueAt = reserve.SchoolCreateDate.Value.Date + start;
            var elapsed = dueAt.HasValue ? Math.Max(0, (DateTime.Now - dueAt.Value).TotalMinutes) : 0;
            var responseDelay = reserve.OwnerApprovalDeadline.HasValue ? Math.Max(0, (DateTime.Now - reserve.OwnerApprovalDeadline.Value).TotalMinutes) : 0;
            var reason = $"درخواست بازپرداخت لغو/رد رزرو پانسیون؛ علت: {reserve.CancelDetail ?? reserve.OwnerDecisionReason ?? "لغو مشتری"}؛ دقیقه پس از زمان رزرو: {elapsed:N0}؛ تأخیر از مهلت پاسخ: {responseDelay:N0} دقیقه";
            return await new Application.Services.ReservationReviewSrv.ReservationRefundService(_context).QueueAsync(
                "pansion", reserve.Id, reserve.BookerId,
                await new Application.Services.ReservationTransferSrv.TransferSettlementService(_context)
                    .CancellationBaseAsync("pansion", reserve.Id, reserve.PaymentPrice, true, ct),
                PansionReserveApprovalRules.RefundLedgerName(reserve.Id), reason, dueAt, ct);
        }

        private Task<PansionReserve> LoadAsync(long reserveId, CancellationToken ct) =>
            _context.PansionReserves
                .Include(r => r.Pansion)
                .Include(r => r.UserPet).ThenInclude(p => p.Pet)
                .AsTracking()
                .FirstOrDefaultAsync(r => r.Id == reserveId, ct);

        // مالک = کاربر ارائه‌دهنده‌ی پانسیون یا مالک نمایندگیِ پانسیون قدیمی (فعال و تأییدشده)
        private Task<bool> IsOwnerAsync(long pansionId, long ownerUserId, CancellationToken ct) =>
            Application.Services.PansionSrvs.PansionOwnershipSrv.PansionOwnershipService.OwnedPansionIds(_context, ownerUserId).AnyAsync(id => id == pansionId, ct);

        private async Task<BaseResultDto> CheckAsync(PansionReserve reserve, long? ownerUserId, CancellationToken ct)
        {
            if (reserve == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            if (ownerUserId.HasValue && !await IsOwnerAsync(reserve.PansionId, ownerUserId.Value, ct))
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            if (!PansionReserveApprovalRules.CanDecide(reserve.IsReserved, reserve.IsCancel, reserve.OwnerDecision))
                return new BaseResultDto(false, Resource.Notification.PansionReserveApprovalNotPending);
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
                _logger.LogError(ex, "Post-commit action {Action} failed for pansion reserve {ReserveId}.", name, reserveId);
            }
        }
    }
}
