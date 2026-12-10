using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationAutomationSrv
{
    public static class ReservationAutomationEligibility
    {
        internal static decimal? VenueReviewAmount(ReservationAutomationSnapshot reservation)
        {
            if (reservation.Kind is not ("clinic" or "groomer") || !reservation.IsPaid || reservation.IsCancelled ||
                !reservation.DoneAt.HasValue || reservation.FinalAmount is not double amount ||
                !double.IsFinite(amount) || amount < 0 || amount >= 1e16)
                return null;
            return Math.Round((decimal)amount, 2, MidpointRounding.AwayFromZero);
        }

        public static bool RequiresProviderReadiness(ReservationAutomationSnapshot reservation) => reservation.Kind switch
        {
            "clinic" => false,
            "coach" or "groomer" or "pansion" => reservation.Decision != 2,
            _ => true
        };

        public static async Task<ReservationAutomationFact> ReadFactAsync(IDataBaseContext db, ReservationAutomationSnapshot r, CancellationToken ct)
        {
            var fact = await db.ReservationAutomationFacts.AsNoTracking().SingleOrDefaultAsync(x => x.Kind == r.Kind && x.ReserveId == r.ReserveId && x.Revision == r.Revision, ct);
            var dispute = await db.ReservationAutomationFacts.AsNoTracking().Where(x => x.Kind == r.Kind && x.ReserveId == r.ReserveId && x.DisputedAt != null)
                .OrderByDescending(x => x.DisputedAt).FirstOrDefaultAsync(ct);
            if (dispute == null || dispute.Revision == r.Revision) return fact;
            fact ??= new ReservationAutomationFact { Kind = r.Kind, ReserveId = r.ReserveId, Revision = r.Revision };
            fact.DisputedAt = dispute.DisputedAt;
            fact.ResolvedAt = dispute.ResolvedAt;
            return fact;
        }

        public static async Task<DateTime?> AnchorAsync(IDataBaseContext db, ReservationAutomationSnapshot r,
            ReservationAutomationFact f, string scenario, CancellationToken ct)
        {
            var disputed = f?.DisputedAt != null && f.ResolvedAt == null;
            var active = r.IsPaid && !r.IsCancelled && r.DoneAt == null && !disputed;
            var accepted = r.Decision is 0 or 2;
            switch (scenario)
            {
                case "provider_accept":
                    if (!active || r.Decision != 1) return null;
                    var transferredAt = r.Kind == "trip" ? null : await db.ReservationTransfers
                        .Where(t => t.Kind == r.Kind && t.ReserveId == r.ReserveId).MaxAsync(t => (DateTime?)t.CreatedAt, ct);
                    return transferredAt ?? r.PaidAt ?? r.CreatedAt;
                case "time_missing": return active && accepted && r.StartAt == null ? r.DecisionAt ?? r.PaidAt ?? r.CreatedAt : null;
                case "customer_time":
                    if (r.IsCancelled || r.DoneAt != null || disputed) return null;
                    return await db.ReservationTimeChanges.Where(x => x.Kind == r.Kind && x.ReserveId == r.ReserveId && x.Status == "pending")
                        .OrderByDescending(x => x.RequestedAt).Select(x => (DateTime?)x.RequestedAt).FirstOrDefaultAsync(ct);
                case "payment":
                    if (r.IsPaid || r.IsCancelled || r.DoneAt != null || !(r.StartAt > DateTime.Now)) return null;
                    return await MarketingSrv.PaymentReminderRules.UnpaidReminderStartAsync(db, r.Kind, r.ReserveId, r.CreatedAt, ct);
                case "provider_ready":
                    if (!RequiresProviderReadiness(r) || !active || !accepted || f?.ReadyAt != null || f?.StartedAt != null || r.NativeStartedAt != null || !r.StartAt.HasValue || DateTime.Now >= r.StartAt) return null;
                    var readyAt = r.StartAt.Value.AddHours(-2);
                    var acceptedAt = r.DecisionAt ?? r.PaidAt ?? r.CreatedAt;
                    return readyAt < acceptedAt ? acceptedAt : readyAt;
                case "provider_start": return active && accepted && f?.StartedAt == null && r.NativeStartedAt == null ? r.StartAt : null;
                case "provider_complete":
                    if (!active || !accepted) return null;
                    if (r.Kind == "coach" && await db.CoachReserves.AnyAsync(x => x.Id == r.ReserveId && x.SessionCount > 1 &&
                        db.CoachTrainingSessions.Count(s => s.CoachReserveId == x.Id && !s.Cancelled && s.CompletedAtUtc != null) < x.SessionCount, ct)) return null;
                    return r.EndAt;
                case "customer_complete":
                    if (VenueReviewAmount(r).HasValue)
                        return f?.AmountConfirmedAt == null && f?.DisputedAt == null ? r.DoneAt : null;
                    return !r.IsCancelled && f?.CustomerCompletedAt == null && f?.DisputedAt == null ? r.DoneAt : null;
                case "provider_decline": return r.Decision == 3 ? r.DecisionAt : null;
                case "customer_no_show": return active && f?.ProviderArrivedAt != null && f.ContactAttemptAt != null ? f.NoShowReportedAt : null;
                case "cancel_review":
                    if (!r.IsCancelled) return null;
                    return await db.ReservationRefundRequests.Where(x => x.Kind == r.Kind && x.ReserveId == r.ReserveId && x.Status == "pending")
                        .OrderBy(x => x.CreatedAt).Select(x => (DateTime?)x.CreatedAt).FirstOrDefaultAsync(ct);
                case "refund":
                    return await db.ReservationRefundRequests.Where(x => x.Kind == r.Kind && x.ReserveId == r.ReserveId && x.Status == "approved" && x.WalletId == null)
                        .OrderBy(x => x.DecidedAt).Select(x => x.DecidedAt).FirstOrDefaultAsync(ct);
                case "dispute": return f?.ResolvedAt == null ? f?.DisputedAt : null;
                case "boarding_handover": return r.Kind == "pansion" && r.IsPaid && accepted && !r.IsCancelled && !disputed && f?.HandoverAt == null && r.NativeHandoverAt == null ? r.EndAt : null;
                default: return null;
            }
        }
    }
}
