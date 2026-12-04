using Application.Common.Dto.Result;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationReviewSrv
{
    public partial class ReservationRefundService
    {
        private readonly IDataBaseContext _context;
        public ReservationRefundService(IDataBaseContext context) => _context = context;
        public static bool ValidKind(string kind) => kind is "clinic" or "coach" or "groomer" or "pansion" or "school";

        public async Task<bool> QueueAsync(string kind, long reserveId, long bookerId, double amount, string sourceKey,
            string reason, DateTime? dueAt = null, CancellationToken ct = default)
        {
            if (!ValidKind(kind) || reserveId <= 0 || bookerId <= 0 || !double.IsFinite(amount) || amount < 0 ||
                string.IsNullOrWhiteSpace(sourceKey) || sourceKey.Length > 450) return false;
            if (amount == 0) return true;
            var owns = _context.CurrentTransaction == null;
            await using var tx = owns ? await _context.BeginTransactionAsync(IsolationLevel.Serializable, ct) : null;
            await _context.AcquireTransactionLockAsync("reserve-refund:" + sourceKey, cancellationToken: ct);
            // Honor old credits too: enabling the approval policy never creates a second historical refund.
            var existing = await _context.ReservationRefundRequests.AsNoTracking().FirstOrDefaultAsync(r => r.SourceKey == sourceKey, ct);
            if (existing != null)
            {
                if (owns) await tx.CommitAsync(ct);
                return existing.Kind == kind && existing.ReserveId == reserveId && existing.UserId == bookerId && existing.Amount == amount;
            }
            var legacy = await _context.Wallets.AsNoTracking().Where(w => w.Name == sourceKey && w.UserId == bookerId && !w.Deleted)
                .Select(w => new { w.IsIncrease, w.Painding, w.Amount }).FirstOrDefaultAsync(ct);
            if (legacy != null)
            {
                // An unspendable legacy pending row is a reconciliation conflict, never a completed refund.
                if (owns) await tx.CommitAsync(ct);
                return legacy.IsIncrease && !legacy.Painding && legacy.Amount == amount;
            }
            else
            {
                _context.ReservationRefundRequests.Add(new ReservationRefundRequest
                {
                    Kind = kind, ReserveId = reserveId, UserId = bookerId, Amount = amount, SourceKey = sourceKey,
                    Reason = Trim(reason, 2000), Status = "pending", CreatedAt = DateTime.Now, DueAt = dueAt
                });
                await _context.SaveChangesAsync(ct);
            }
            if (owns) await tx.CommitAsync(ct);
            return true;
        }

        // Only called by the Admin area's permission-checked controller.
        public async Task<BaseResultDto> DecideAsync(long requestId, long adminId, bool approve, string note, CancellationToken ct = default)
        {
            note = note?.Trim();
            if (adminId <= 0 || (!approve && string.IsNullOrWhiteSpace(note)) || note?.Length > 2000)
                return new BaseResultDto(false, "برای رد بازپرداخت، دلیل را وارد کنید (حداکثر ۲۰۰۰ نویسه).");
            var target = await _context.ReservationRefundRequests.AsNoTracking().Where(r => r.Id == requestId)
                .Select(r => new { r.Kind, r.ReserveId }).FirstOrDefaultAsync(ct);
            if (target == null) return new BaseResultDto(false, Resource.Notification.NothingFound);
            await using var tx = await _context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await _context.AcquireTransactionLockAsync($"reserve-edit:{target.Kind}:{target.ReserveId}", cancellationToken: ct);
            await _context.AcquireTransactionLockAsync($"refund-decision:{requestId}", cancellationToken: ct);
            var request = await _context.ReservationRefundRequests.AsTracking().FirstOrDefaultAsync(r => r.Id == requestId, ct);
            if (request == null) return new BaseResultDto(false, Resource.Notification.NothingFound);
            await _context.Entry(request).ReloadAsync(ct);
            if (request.Status != "pending")
                return new BaseResultDto(request.Status == (approve ? "approved" : "rejected"), "این درخواست قبلاً بررسی شده است.");
            if (!double.IsFinite(request.Amount) || request.Amount <= 0)
                return new BaseResultDto(false, "مبلغ بازپرداخت معتبر نیست.");
            await _context.AcquireTransactionLockAsync("reserve-refund:" + request.SourceKey, cancellationToken: ct);
            // A deadline extension can withdraw this obligation while this decision
            // waits for the source lock. Never credit a stale pending request.
            await _context.Entry(request).ReloadAsync(ct);
            if (request.Status != "pending")
                return new BaseResultDto(false, "این درخواست دیگر در انتظار بررسی نیست؛ اطلاعات را به‌روزرسانی کنید.");
            var now = DateTime.Now;
            if (approve)
            {
                var wallet = await _context.Wallets.AsTracking().FirstOrDefaultAsync(w => w.Name == request.SourceKey &&
                    w.UserId == request.UserId && !w.Deleted, ct);
                if (wallet != null && (!wallet.IsIncrease || wallet.Amount != request.Amount || wallet.Painding))
                    return new BaseResultDto(false, "ردیف کیف پول نیازمند بررسی مالی است.");
                if (wallet == null)
                {
                    wallet = new Wallet { Name = request.SourceKey, UserId = request.UserId, Amount = request.Amount,
                        IsIncrease = true, Painding = false, CreateDate = now };
                    // Wallet target references have unique indexes and belong to the original debit.
                    // Refunds link through ReservationRefundRequest.WalletId and immutable SourceKey.
                    _context.Wallets.Add(wallet);
                    await _context.SaveChangesAsync(ct);
                }
                request.WalletId = wallet.Id;
                if (request.SourceKey.StartsWith("ClinicPackageRefund:") && long.TryParse(request.SourceKey.Split(':').Last(), out var itemId))
                    await _context.ClinicReserveItems.Where(i => i.Id == itemId && i.ClinicReserveId == request.ReserveId)
                        .ExecuteUpdateAsync(s => s.SetProperty(i => i.RefundDate, now), ct);
            }
            request.Status = approve ? "approved" : "rejected";
            request.DecidedAt = now;
            request.DecidedByUserId = adminId;
            request.DecisionNote = note;
            if (request.SourceKey.StartsWith("PaymentRefund:") && long.TryParse(request.SourceKey.Split(':').Last(), out var refundedPaymentId))
                await _context.Payments.Where(p => p.Id == refundedPaymentId && p.GatewayStatus == "REFUND_PENDING_ADMIN")
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.GatewayStatus, approve ? "REFUNDED_TO_WALLET" : "REFUND_REJECTED_ADMIN"), ct);
            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new BaseResultDto(true, approve ? "بازپرداخت تأیید و مبلغ به کیف پول واریز شد." : "درخواست بازپرداخت رد شد.");
        }

        private static string Trim(string value, int max) => string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(max, value.Trim().Length)];
    }
}
