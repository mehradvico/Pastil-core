using Application.Common.Dto.Result;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationReviewSrv
{
    public class ReservationDeadlineExtensionDto
    {
        public int Minutes { get; set; } = 1440;
        public string Reason { get; set; }
    }

    public partial class ReservationRefundService
    {
        public const string DeadlineExtended = "deadline-extend";

        public async Task<BaseResultDto> ExtendDeadlineAsync(string kind, long id,
            ReservationDeadlineExtensionDto dto, long adminId, CancellationToken ct = default)
        {
            if (adminId <= 0 || id <= 0 || dto == null || dto.Minutes < 15 || dto.Minutes > 10080 ||
                string.IsNullOrWhiteSpace(dto.Reason) || dto.Reason.Trim().Length > 200 ||
                kind is not ("clinic" or "coach" or "groomer" or "pansion"))
                return new(false, "مدت تمدید باید بین ۱۵ دقیقه و ۷ روز و دلیل بین ۱ تا ۲۰۰ نویسه باشد.");

            var source = char.ToUpperInvariant(kind[0]) + kind.Substring(1) + "ReserveRefund:" + id;
            await using var tx = await _context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{id}", cancellationToken: ct);
            var refunds = await _context.ReservationRefundRequests.AsNoTracking()
                .Where(r => r.Kind == kind && r.ReserveId == id).OrderBy(r => r.Id).ToListAsync(ct);
            foreach (var refund in refunds)
                await _context.AcquireTransactionLockAsync("refund-decision:" + refund.Id, cancellationToken: ct);
            await _context.AcquireTransactionLockAsync("reserve-refund:" + source, cancellationToken: ct);
            await _context.AcquireTransactionLockAsync($"reserve-deadline:{kind}:{id}", cancellationToken: ct);

            var reserve = await LoadReserveAsync(kind, id, ct);
            if (reserve == null) return new(false, Resource.Notification.NothingFound);
            var entry = _context.Entry(reserve);
            entry.State = EntityState.Unchanged;
            await entry.ReloadAsync(ct);
            var decision = Property(reserve, "OwnerDecision") as int?;
            var cancelled = Property(reserve, "IsCancel") as bool? == true;
            if (Property(reserve, "IsReserved") as bool? != true ||
                Property(reserve, "DoneDate") != null || Property(reserve, "Permitted") as bool? == true ||
                Property(reserve, "Status") as int? == 2 ||
                Property(reserve, "CancelledByBooker") as bool? == true ||
                (cancelled ? decision != 4 : decision != 1))
                return new(false, "فقط رزرو پرداخت‌شدهٔ منتظر پاسخ یا لغوشده به علت پایان مهلت قابل تمدید است.");

            var currentRefunds = await _context.ReservationRefundRequests.AsTracking()
                .Where(r => r.Kind == kind && r.ReserveId == id).ToListAsync(ct);
            if (currentRefunds.Any(r => r.Status == "approved" || r.WalletId != null) ||
                currentRefunds.Any(r => r.Status == "pending" && r.SourceKey != source) ||
                await _context.Wallets.AnyAsync(w => w.Name == source && !w.Deleted, ct))
                return new(false, "رزرو دارای بازپرداخت یا درخواست مالی وابسته است؛ ابتدا وضعیت مالی بررسی شود.");

            if (cancelled && await HasRecoveryConflictAsync(kind, id, reserve, ct))
                return new(false, "ظرفیت این بازه یا سفر وابسته نیاز به بررسی دارد؛ بازگردانی انجام نشد.");

            var now = DateTime.Now;
            var previous = Property(reserve, "OwnerApprovalDeadline") as DateTime?;
            var deadline = (previous.HasValue && previous > now ? previous.Value : now).AddMinutes(dto.Minutes);
            foreach (var refund in currentRefunds.Where(r => r.SourceKey == source))
            {
                // Archive the obligation instead of deleting it. A later cancellation needs
                // the canonical key to create a fresh refund request.
                refund.SourceKey = source + ":archived:" + refund.Id;
                if (refund.Status == "pending")
                {
                    refund.Status = "withdrawn";
                    refund.DecidedAt = now;
                    refund.DecidedByUserId = adminId;
                    refund.DecisionNote = "بازگردانی رزرو و تمدید مهلت: " + dto.Reason.Trim();
                }
            }
            entry.Property("IsCancel").CurrentValue = false;
            entry.Property("CancelDate").CurrentValue = null;
            entry.Property("CancelDetail").CurrentValue = null;
            if (entry.Metadata.FindProperty("CancelledByBooker") != null)
                entry.Property("CancelledByBooker").CurrentValue = false;
            entry.Property("OwnerDecision").CurrentValue = 1;
            entry.Property("OwnerDecisionDate").CurrentValue = null;
            entry.Property("OwnerDecisionReason").CurrentValue = null;
            entry.Property("OwnerApprovalDeadline").CurrentValue = deadline;
            _context.ReservationTimeChanges.Add(new ReservationTimeChange
            {
                Kind = kind, ReserveId = id, CurrentStart = previous, ProposedStart = deadline,
                Reason = dto.Reason.Trim(), ProposedByUserId = adminId, RequestedAt = now,
                DecidedAt = now, Status = DeadlineExtended
            });
            await _context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(true, "مهلت پاسخ تمدید شد؛ رزرو منتظر تأیید ارائه‌دهنده است.");
        }

        // Recovery reserves capacity again. Conservatively require manual review when
        // another paid booking occupies this venue's interval; never oversell a slot.
        private async Task<bool> HasRecoveryConflictAsync(string kind, long id, object reserve, CancellationToken ct)
        {
            var start = Property(reserve, "DoDate") as DateTime? ?? Property(reserve, "FromDate") as DateTime?;
            var end = Property(reserve, "EndDate") as DateTime? ?? Property(reserve, "ToDate") as DateTime?;
            if (kind == "pansion" && !start.HasValue && Property(reserve, "SchoolCreateDate") is DateTime day &&
                TimeSpan.TryParse(Property(reserve, "StartTime") as string, out var fromTime) &&
                TimeSpan.TryParse(Property(reserve, "EndTime") as string, out var toTime))
            {
                start = day.Date + fromTime;
                end = day.Date + toTime;
                if (end <= start) end = end.Value.AddDays(1);
            }
            if (!start.HasValue || !end.HasValue) return true;
            var pet = (long)Property(reserve, "UserPetId");
            if (await _context.ClinicReserves.AnyAsync(r => (kind != "clinic" || r.Id != id) && r.UserPetId == pet && r.IsReserved && !r.IsCancel && r.DoDate < end && r.EndDate > start, ct) ||
                await _context.CoachReserves.AnyAsync(r => (kind != "coach" || r.Id != id) && r.UserPetId == pet && r.IsReserved && !r.IsCancel && r.DoDate < end && r.EndDate > start, ct) ||
                await _context.GroomerReserves.AnyAsync(r => (kind != "groomer" || r.Id != id) && r.UserPetId == pet && r.IsReserved && !r.IsCancel && r.DoDate < end && r.EndDate > start, ct) ||
                await _context.PansionReserves.AnyAsync(r => (kind != "pansion" || r.Id != id) && r.UserPetId == pet && r.IsReserved && !r.IsCancel &&
                    ((r.FromDate < end && r.ToDate > start) || (r.SchoolCreateDate != null && r.SchoolCreateDate.Value.Date >= start.Value.Date && r.SchoolCreateDate.Value.Date <= end.Value.Date)), ct))
                return true;
            var holdSince = DateTime.Now.AddMinutes(-15);
            switch (kind)
            {
                case "clinic":
                    var clinic = (long)Property(reserve, "ClinicId");
                    return await _context.Trips.AnyAsync(t => t.ClinicReserveId == id, ct) ||
                        await _context.ClinicReserves.AnyAsync(r => r.Id != id && r.ClinicId == clinic && (r.IsReserved || r.CreateDate > holdSince) && !r.IsCancel && r.DoDate < end && r.EndDate > start, ct);
                case "coach":
                    var coach = (long)Property(reserve, "CoachId");
                    return await _context.Trips.AnyAsync(t => t.CoachReserveId == id, ct) ||
                        await _context.CoachReserves.AnyAsync(r => r.Id != id && r.CoachId == coach && (r.IsReserved || r.CreateDate > holdSince) && !r.IsCancel && r.DoDate < end && r.EndDate > start, ct) ||
                        await (from s in _context.CoachTrainingSessions join r in _context.CoachReserves on s.CoachReserveId equals r.Id
                            where r.Id != id && r.CoachId == coach && r.IsReserved && !r.IsCancel && !s.Cancelled && s.CompletedAtUtc == null && s.ScheduledAt < end && s.ScheduledAt.AddMinutes(r.DurationMinutes) > start
                            select s.Id).AnyAsync(ct);
                case "groomer":
                    var groomer = (long)Property(reserve, "GroomerId");
                    return await _context.Trips.AnyAsync(t => t.GroomerReserveId == id, ct) ||
                        await _context.GroomerReserves.AnyAsync(r => r.Id != id && r.GroomerId == groomer && (r.IsReserved || r.CreateDate > holdSince) && !r.IsCancel && r.DoDate < end && r.EndDate > start, ct);
                case "pansion":
                    var pansion = (long)Property(reserve, "PansionId");
                    return await _context.Trips.AnyAsync(t => t.PansionReserveId == id, ct) ||
                        await _context.PansionReserves.AnyAsync(r => r.Id != id && r.PansionId == pansion && (r.IsReserved || r.CreateDate > holdSince) && !r.IsCancel &&
                            ((r.FromDate < end && r.ToDate > start) || (r.SchoolCreateDate != null && r.SchoolCreateDate.Value.Date >= start.Value.Date && r.SchoolCreateDate.Value.Date <= end.Value.Date)), ct);
                default: return true;
            }
        }
    }
}
