using Application.Common.Interface;
using Application.Common.Enumerable.Code;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.GroomerSrvs.GroomerReserveSrv;
using Application.Services.CoachSrvs.CoachReserveSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ReservationReviewSrv
{
    public sealed class CustomerBookingReviews
    {
        public const string PushLabel = "PushCustomerBookingReview";
        public const int ReviewDays = 7;
        private readonly IDataBaseContext db;
        public CustomerBookingReviews(IDataBaseContext db) { this.db = db; }

        public sealed class Target
        {
            public long OwnerId { get; set; }
            public string Customer { get; set; }
            public long? VenueId { get; set; }
            public string Venue { get; set; }
            public DateTime? Completed { get; set; }
            public bool Submitted { get; set; }
            public bool Eligible => !Submitted && Completed.HasValue && Completed.Value.AddDays(ReviewDays) > DateTime.Now;
        }

        private IQueryable<Target> Completed(string kind, long id)
        {
            switch (kind)
            {
                case "clinic":
                    return db.ClinicReserves.Where(r => r.Id == id && r.IsReserved && !r.IsCancel &&
                        r.Status == (int)ClinicReserveStatusEnum.Complete)
                        .Select(r => new Target { OwnerId = r.BookerId, Customer = r.Booker.FirstName,
                            VenueId = r.ClinicId, Venue = r.Clinic.Name, Completed = r.DoneDate,
                            Submitted = db.ClinicComments.Any(c => c.ClinicReserveId == r.Id) });
                case "groomer":
                    return db.GroomerReserves.Where(r => r.Id == id && r.IsReserved && !r.IsCancel &&
                        r.Status == (int)GroomerReserveStatusEnum.Complete)
                        .Select(r => new Target { OwnerId = r.BookerId, Customer = r.Booker.FirstName,
                            VenueId = r.GroomerId, Venue = r.Groomer.Name, Completed = r.DoneDate,
                            Submitted = db.GroomerComments.Any(c => c.GroomerReserveId == r.Id) });
                case "coach":
                    return db.CoachReserves.Where(r => r.Id == id && r.IsReserved && !r.IsCancel &&
                        r.Status == (int)CoachReserveStatusEnum.Complete)
                        .Select(r => new Target { OwnerId = r.BookerId, Customer = r.Booker.FirstName,
                            VenueId = r.CoachId, Venue = r.Coach.Name, Completed = r.DoneDate,
                            Submitted = db.CoachComments.Any(c => c.CoachReserveId == r.Id) });
                case "pansion":
                    return db.PansionReserves.Where(r => r.Id == id && r.IsReserved && !r.IsCancel &&
                        r.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Complete)
                        .Select(r => new Target { OwnerId = r.BookerId, Customer = r.Booker.FirstName,
                            VenueId = r.PansionId, Venue = r.Pansion.Name, Completed = r.DoneDate,
                            Submitted = db.PansionComments.Any(c => c.PansionReserveId == r.Id) });
                case "trip":
                    return db.Trips.Where(t => t.Id == id && t.DriverId != null &&
                        t.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted)
                        .Select(t => new Target { OwnerId = t.UserId, VenueId = t.DriverId, Venue = t.Driver.Name,
                            Completed = t.ProgressUpdateDate, Submitted = t.UserRate > 0 });
                default: return null;
            }
        }

        public async Task<Target> ForCustomerAsync(string kind, long id, long customerId)
        {
            var query = Completed(kind, id);
            return query == null ? null : await query.Where(r => r.OwnerId == customerId).FirstOrDefaultAsync();
        }

        public const string LegacyMarketingLabel = "PushAutomationRES6";
        private const string LegacyPansionLabel = "PushPansionReserveReviewReminder";
        private const string TripLabel = "PushTripReviewRequested";

        public static bool IsInvitation(string label) =>
            label is PushLabel or LegacyMarketingLabel or LegacyPansionLabel or TripLabel;

        public static string ReviewPath(string kind, long id) => kind switch
        {
            "pansion" => $"/reserve?reviewType=pansion&reserveId={id}",
            "groomer" => $"/groomer/reserve-{id}?review=1",
            "trip" => $"/trip/{id}?review=1",
            _ => $"/{kind}/reserve-center-{id}?review=1"
        };

        // Older marketing reminders identify the booking in their event URL.
        public static (string Kind, long Id) InvitationTarget(string label, PushNotification notice)
        {
            string kind = null, number = null;
            switch (label)
            {
                case PushLabel: kind = notice.Token4; number = notice.Token3; break;
                case LegacyPansionLabel: kind = "pansion"; number = notice.Token3; break;
                case TripLabel: kind = "trip"; number = notice.Token1; break;
                case LegacyMarketingLabel:
                    const string marker = "notification_event=";
                    var index = notice.Token5?.LastIndexOf(marker, StringComparison.Ordinal) ?? -1;
                    if (index < 0) break;
                    var parts = Uri.UnescapeDataString(notice.Token5[(index + marker.Length)..]).Split(':');
                    if (parts.Length == 3 && parts[2] is ("review-first" or "review-second"))
                        (kind, number) = (parts[0], parts[1]);
                    break;
            }
            return kind is ("clinic" or "coach" or "groomer" or "pansion" or "trip") &&
                long.TryParse(number, out var id) && id > 0 ? (kind, id) : (null, 0);
        }

        // All review senders, including reminders queued by older API versions, share this claim.
        public async Task<bool> TryClaimInvitationAsync(string label, PushNotification notice)
        {
            var (kind, id) = InvitationTarget(label, notice);
            await using var tx = db.CurrentTransaction == null
                ? await db.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted) : null;
            await db.AcquireTransactionLockAsync($"review-push:{notice.UserId}:{kind}:{id}");
            var expectedAttempt = notice.AttemptCount;
            await db.Entry(notice).ReloadAsync();
            if (notice.IsSend || notice.Status.HasValue || notice.AttemptCount != expectedAttempt ||
                notice.NextAttemptDate > DateTime.Now) return false;

            var target = await ForCustomerAsync(kind, id, notice.UserId);
            var reason = target?.Eligible == true ? null : "REVIEW_NO_LONGER_PENDING";
            if (reason == null)
            {
                var number = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var first = MarketingSrv.MessageAutomationRules.EventPath("/reserve", $"{kind}:{number}:review-first");
                var second = MarketingSrv.MessageAutomationRules.EventPath("/reserve", $"{kind}:{number}:review-second");
                var alreadyClaimed = await db.PushNotifications.AnyAsync(n => n.Id != notice.Id && n.UserId == notice.UserId &&
                    n.IsSend && (n.Status == true || n.Status == null) &&
                    ((n.PushPattern.PushType.Label == PushLabel && n.Token4 == kind && n.Token3 == number) ||
                     (kind == "pansion" && n.PushPattern.PushType.Label == LegacyPansionLabel && n.Token3 == number) ||
                     (kind == "trip" && n.PushPattern.PushType.Label == TripLabel && n.Token1 == number) ||
                     (n.PushPattern.PushType.Label == LegacyMarketingLabel && (n.Token5 == first || n.Token5 == second))));
                if (alreadyClaimed) reason = "REVIEW_INVITATION_ALREADY_SENT";
            }
            notice.IsSend = true;
            notice.NextAttemptDate = null;
            if (reason == null) notice.AttemptCount++;
            else { notice.Status = false; notice.StatusText = reason; }
            await db.SaveChangesAsync();
            if (tx != null) await tx.CommitAsync();
            return reason == null;
        }

        // Called in the same transaction as the single successful transition to completed.
        public async Task QueueAsync(string kind, long id)
        {
            var row = await Completed(kind, id).FirstOrDefaultAsync();
            if (row?.Eligible != true) return;
            var patternId = await db.PushPatterns.Where(p => p.PushType.Label == PushLabel && p.IsActive &&
                !db.PushSettings.Any(s => s.PushPatternId == p.Id && !s.IsEnabled))
                .OrderBy(p => p.Id).Select(p => (long?)p.Id).FirstOrDefaultAsync();
            if (!patternId.HasValue) return;
            var label = kind switch { "clinic" => "کلینیک", "groomer" => "آرایشگاه", "coach" => "مربی", _ => "پانسیون" };
            var venue = row.Venue?.Trim() ?? "";
            var display = venue.StartsWith(label, StringComparison.Ordinal) ? venue : (label + " " + venue).Trim();
            var path = ReviewPath(kind, id);
            var now = DateTime.Now;
            db.PushNotifications.Add(new PushNotification { UserId = row.OwnerId, PushPatternId = patternId.Value,
                Token1 = string.IsNullOrWhiteSpace(row.Customer) ? "همراه" : row.Customer.Trim(),
                Token2 = display, Token3 = id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Token4 = kind, Token5 = path, CreateDate = now, SendDate = now });
            await db.SaveChangesAsync();
        }
    }
}
