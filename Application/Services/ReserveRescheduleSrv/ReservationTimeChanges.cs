using Application.Common.Enumerable.Code;
using Application.Services.ReserveRescheduleSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReserveRescheduleSrv
{
    public record PendingRescheduleDto(long Id, DateTime? CurrentStart, DateTime ProposedStart)
    {
        public static PendingRescheduleDto From(ReservationTimeChange change) =>
            new(change.Id, change.CurrentStart, change.ProposedStart);
    }

    public class ReservationTimeChanges
    {
        public const string Pending = "pending", Accepted = "accepted", Declined = "declined",
            Superseded = "superseded", Expired = "expired", Applied = "applied";
        public const string NoLongerPending = "این پیشنهاد دیگر قابل پاسخ نیست. زمان فعلی رزرو را بررسی کنید.";
        public const string AwaitingBooker = "پیشنهاد تغییر زمان برای کاربر ثبت شد.";

        private readonly IDataBaseContext _context;
        public ReservationTimeChanges(IDataBaseContext context) => _context = context;

        public Task LockAsync(string kind, long reserveId, CancellationToken ct = default) =>
            _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{reserveId}", cancellationToken: ct);

        public async Task<ReservationTimeChange> FindAsync(string kind, long reserveId, long proposalId, CancellationToken ct = default)
        {
            var local = _context.ReservationTimeChanges.Local.FirstOrDefault(c =>
                c.Id == proposalId && c.Kind == kind && c.ReserveId == reserveId);
            if (local != null)
            {
                var entry = _context.Entry(local);
                await entry.ReloadAsync(ct);
                return entry.State == EntityState.Detached ? null : local;
            }
            return await _context.ReservationTimeChanges.AsTracking().FirstOrDefaultAsync(c =>
                c.Kind == kind && c.ReserveId == reserveId && c.Id == proposalId, ct);
        }

        public Task<PendingRescheduleDto> PendingAsync(string kind, long id, DateTime? currentStart, TimeSpan minLead, CancellationToken ct = default)
        {
            var now = DateTime.Now;
            var earliest = now + minLead;
            return _context.ReservationTimeChanges.AsNoTracking()
                .Where(c => c.Kind == kind && c.ReserveId == id && c.Status == Pending && c.CurrentStart == currentStart
                    && (c.CurrentStart == null || c.CurrentStart > now) && c.ProposedStart > now && c.ProposedStart >= earliest)
                .Select(c => new PendingRescheduleDto(c.Id, c.CurrentStart, c.ProposedStart)).FirstOrDefaultAsync(ct);
        }

        // The caller holds the reservation lock until both the proposal and the notification have committed.
        public async Task<ReservationTimeChange> RecordAsync(string kind, long reserveId, DateTime? currentStart,
            DateTime proposedStart, long proposedByUserId, long bookerId, DateTime now, long? slotId = null,
            string reason = null, CancellationToken ct = default)
        {
            var previous = await _context.ReservationTimeChanges.AsTracking().SingleOrDefaultAsync(c =>
                c.Kind == kind && c.ReserveId == reserveId && c.Status == Pending, ct);
            if (previous != null)
                previous = await FindAsync(kind, reserveId, previous.Id, ct);
            if (previous != null)
            {
                if (previous.CurrentStart == currentStart && previous.ProposedStart == proposedStart &&
                    previous.SlotId == slotId && previous.Reason == reason && previous.ProposedByUserId == proposedByUserId)
                    return previous;

                var deadline = Deadline(previous);
                await InvalidateAsync(previous, deadline < now ? Expired : Superseded, deadline < now ? deadline : now, ct);
                // Release the filtered unique index before inserting its replacement in this transaction.
                await _context.SaveChangesAsync(ct);
            }
            var change = new ReservationTimeChange
            {
                Kind = kind, ReserveId = reserveId, CurrentStart = currentStart, ProposedStart = proposedStart,
                ProposedByUserId = proposedByUserId, SlotId = slotId, Reason = reason, RequestedAt = now, Status = Pending
            };
            _context.ReservationTimeChanges.Add(change);
            var url = kind switch
            {
                "clinic" or "coach" => $"/{kind}/reserve-center-{reserveId}",
                _ => $"/{kind}/reserve-{reserveId}"
            };
            await QueuePushAsync(change, bookerId, "پیشنهاد تغییر زمان رزرو",
                $"زمان پیشنهادی {DisplayTime(proposedStart)} است. برای تأیید یا رد، رزرو را باز کنید.", url, true, now, ct);
            return change;
        }

        public async Task RespondAsync(ReservationTimeChange change, bool accept, DateTime now, CancellationToken ct = default)
        {
            Close(change, accept ? Accepted : Declined, now);
            await DiscardQueuedOfferAsync(change, ct);
            var url = change.Kind switch
            {
                "pansion" => "/pansionProfile/pansionReserve",
                "school" => "/providers",
                _ => $"/{change.Kind}Profile/reserves"
            };
            var title = accept ? "کاربر زمان پیشنهادی را تأیید کرد" : "کاربر زمان پیشنهادی را رد کرد";
            var booked = accept ? change.ProposedStart : change.CurrentStart;
            var body = booked.HasValue ? $"وقت قطعی رزرو {change.ReserveId}، {DisplayTime(booked.Value)} است."
                : $"وقت رزرو {change.ReserveId} هنوز تعیین نشده است.";
            await QueuePushAsync(change, change.ProposedByUserId.Value, title, body, url, false, now, ct);
        }

        private Task DiscardQueuedOfferAsync(ReservationTimeChange change, CancellationToken ct)
        {
            var key = $"{change.Kind}:{change.ReserveId}";
            return _context.PushNotifications.Where(p => !p.IsSend && p.Status == null && p.Token4 == key &&
                    p.Token5 == "offer" && p.PushPattern.PushType.Label == nameof(PushTypeEnum.PushReserveTimeChange))
                .ExecuteUpdateAsync(set => set.SetProperty(p => p.IsSend, true).SetProperty(p => p.Status, false)
                    .SetProperty(p => p.StatusText, "RESCHEDULE_OFFER_CLOSED"), ct);
        }

        public Task InvalidateAsync(ReservationTimeChange change, string status, DateTime now, CancellationToken ct = default)
        {
            Close(change, status, now);
            return DiscardQueuedOfferAsync(change, ct);
        }

        private async Task QueuePushAsync(ReservationTimeChange change, long userId, string title, string body,
            string url, bool offer, DateTime now, CancellationToken ct)
        {
            var pattern = await _context.PushPatterns.AsNoTracking()
                .Where(p => p.PushType.Label == nameof(PushTypeEnum.PushReserveTimeChange) && p.IsActive &&
                    !_context.PushSettings.Any(s => s.PushPatternId == p.Id && !s.IsEnabled))
                .Select(p => (long?)p.Id).FirstOrDefaultAsync(ct);
            if (!pattern.HasValue) return;
            _context.PushNotifications.Add(new PushNotification
            {
                UserId = userId, PushPatternId = pattern.Value, CreateDate = now, Title = title, Body = body, Url = url,
                Token1 = title, Token2 = body, Token3 = url, Token4 = $"{change.Kind}:{change.ReserveId}",
                Token5 = offer ? "offer" : "decision"
            });
        }

        public async Task<bool> IsOfferCurrentAsync(PushNotification notification)
        {
            var key = notification.Token4?.Split(':');
            if (key?.Length != 2 || !long.TryParse(key[1], out var reserveId)) return false;
            var kind = key[0];
            var change = await _context.ReservationTimeChanges.AsNoTracking().SingleOrDefaultAsync(c =>
                c.Status == Pending && c.Kind == kind && c.ReserveId == reserveId &&
                c.RequestedAt == notification.CreateDate);
            if (change == null || Deadline(change) <= DateTime.Now) return false;
            return change.Kind switch
            {
                "clinic" => await _context.ClinicReserves.AnyAsync(r => r.Id == change.ReserveId && r.BookerId == notification.UserId
                    && r.IsReserved && !r.IsCancel && r.DoneDate == null && r.DoDate == change.CurrentStart),
                "coach" => await _context.CoachReserves.AnyAsync(r => r.Id == change.ReserveId && r.BookerId == notification.UserId
                    && r.IsReserved && !r.IsCancel && r.DoneDate == null && r.DoDate == change.CurrentStart),
                "groomer" => await _context.GroomerReserves.AnyAsync(r => r.Id == change.ReserveId && r.BookerId == notification.UserId
                    && r.IsReserved && !r.IsCancel && r.DoneDate == null && r.DoDate == change.CurrentStart),

                "pansion" => await _context.PansionReserves.AnyAsync(r => r.Id == change.ReserveId && r.BookerId == notification.UserId
                    && r.IsReserved && !r.IsCancel && r.DoneDate == null),
                "school" => await _context.SchoolReserves.AnyAsync(r => r.Id == change.ReserveId && r.BookerId == notification.UserId
                    && r.IsReserved && !r.IsCancel && r.DoneDate == null),
                _ => false
            };
        }

        public static void Close(ReservationTimeChange change, string status, DateTime now)
        {
            change.Status = status;
            change.DecidedAt = now;
        }

        public static DateTime Deadline(ReservationTimeChange change)
        {
            var lead = change.Kind switch
            {
                "clinic" => ClinicSrvs.ClinicReserveSrv.ClinicReserveRules.MinLead,
                "coach" => CoachSrvs.CoachReserveSrv.CoachReserveRules.MinLead,
                "groomer" => GroomerSrvs.GroomerReserveSrv.GroomerReserveRules.MinLead,
                _ => TimeSpan.Zero
            };
            var latest = change.ProposedStart - lead;
            return change.CurrentStart is DateTime current && current < latest ? current : latest;
        }

        public static (string Status, DateTime? At) Outcome(ReservationTimeChange change, DateTime now, DateTime? closedAt)
        {
            if (change.Status != Pending) return (change.Status, change.DecidedAt);
            var deadline = Deadline(change);
            if (closedAt < deadline) deadline = closedAt.Value;
            return deadline < now ? (Expired, deadline) : (Pending, null);
        }

        public static string DisplayTime(DateTime at) =>
            ReservationScheduleRules.JalaliDate(at) + " ساعت " + ReservationScheduleRules.Time(at);
    }
}
