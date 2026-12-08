using Entities.Entities.NotificationWorkflowField;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv.Workflows
{
    public static class SixScenarioEligibility
    {
        public static async Task<bool> IsCurrentAsync(IDataBaseContext db, string key, long user, DateTimeOffset? at = null)
        {
            var now = at ?? DateTimeOffset.UtcNow;
            var local = now.LocalDateTime;
            var today = now.ToOffset(TimeSpan.FromMinutes(210)).Date;
            var parts = key.Split(':');
            if (parts.Length < 2) return false;
            if (parts[0] == "capacity-week")
            {
                if (parts.Length != 4 || !long.TryParse(parts[2], out var venueId) || !DateTime.TryParseExact(parts[3], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) || from <= today) return false;
                return parts[1] switch
                {
                    "clinic" => await db.Clinics.AnyAsync(v => v.Id == venueId && v.OwnerId == user && v.Active && v.Approved && v.ShowToSite && !v.Deleted),
                    "coach" => await db.Coaches.AnyAsync(v => v.Id == venueId && v.OwnerId == user && v.Active && v.Approved && v.ShowToSite && !v.Deleted),
                    "groomer" => await db.Groomers.AnyAsync(v => v.Id == venueId && v.OwnerId == user && v.Active && v.Approved && v.ShowToSite && !v.Deleted),
                    _ => false
                };
            }
            if (parts[0] == "stay-report-request")
            {
                if (!DateTime.TryParseExact(parts[1], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || date != today) return false;
                return await db.PansionReserves.AnyAsync(r => r.IsReserved && !r.IsCancel && r.StatusId == 47 && r.OwnerDecision == 2 && r.FromDate.Value.Date <= today && r.ToDate.Value.Date >= today &&
                    r.Pansion.Provider.UserId == user &&
                    db.PansionStayEvents.Any(e => e.PansionReserveId == r.Id && e.Kind == PansionStayEventKind.Arrival) &&
                    !db.PansionStayEvents.Any(e => e.PansionReserveId == r.Id && e.Kind == PansionStayEventKind.DailyReport && e.ReportDate == today));
            }
            if (parts[0] == "stay-digest")
            {
                if (!DateTime.TryParseExact(parts[1], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || date != today) return false;
                return await (from e in db.PansionStayEvents join r in db.PansionReserves on e.PansionReserveId equals r.Id
                              where r.BookerId == user && r.IsReserved && !r.IsCancel && r.StatusId == 47 && r.OwnerDecision == 2 && e.ReportDate == today && e.Kind == PansionStayEventKind.DailyReport
                              select e.Id).AnyAsync();
            }
            if (!long.TryParse(parts[1], out var id)) return false;
            if (parts[0] == "coach-course-completed")
                return await db.CoachReserves.AnyAsync(r => r.Id == id && r.IsReserved && !r.IsCancel && r.Status == 1 && r.SessionCount > 1 &&
                    (r.Coach.OwnerId == user || r.AssigneeUserId == user) && db.CoachTrainingSessions.Count(s => s.CoachReserveId == r.Id && !s.Cancelled && s.CompletedAtUtc != null) >= r.SessionCount);
            if (parts[0] == "coach-progress")
            {
                var r = await db.CoachReserves.Where(r => r.Id == id && r.BookerId == user && r.IsReserved && !r.IsCancel && r.Status == 1 && r.OwnerDecision == 2 && r.SessionCount > 1)
                    .Select(r => new { r.DoDate, r.SessionCount, r.UserPetId, r.CoachId }).FirstOrDefaultAsync();
                if (r == null) return false;
                var sessions = await db.CoachTrainingSessions.AsNoTracking().Where(s => s.CoachReserveId == id).ToListAsync();
                var done = sessions.Count(s => !s.Cancelled && s.CompletedAtUtc != null);
                var anchor = sessions.Count > 0 ? sessions.Max(s => s.UpdatedAtUtc).ToLocalTime() : r.DoDate;
                if (done >= r.SessionCount || anchor > local.AddDays(-10) || sessions.Any(s => !s.Cancelled && s.CompletedAtUtc == null && s.ScheduledAt >= local)) return false;
                if (parts.Length != 4 || key != $"coach-progress:{id}:{done}:{anchor.Ticks}") return false;
                return !await db.CoachReserves.AnyAsync(n => n.Id != id && n.BookerId == user && n.UserPetId == r.UserPetId && n.CoachId == r.CoachId && !n.IsCancel && n.CreateDate > anchor);
            }
            if (parts[0] == "stay-event")
                return await (from e in db.PansionStayEvents join r in db.PansionReserves on e.PansionReserveId equals r.Id
                              where e.Id == id && r.BookerId == user && r.IsReserved && !r.IsCancel && r.StatusId == 47 && r.OwnerDecision == 2 && r.ToDate.Value.Date >= today
                              select e.Id).AnyAsync();
            if (parts[0] == "delivery-resolution")
                return await (from result in db.OrderDeliveryResolutions join order in db.ProductOrders on result.ProductOrderId equals order.Id
                              where result.Id == id && order.UserId == user && order.IsPaid && !order.Deleted && order.UserReceivedDate == result.ReportedAt
                              select result.Id).AnyAsync();
            if (parts[0] == "campaign")
            {
                var utc = now.UtcDateTime;
                var campaign = await db.NotificationCampaigns.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id && c.Active && c.ApprovedAtUtc != null && c.StartsAtUtc <= utc && c.EndsAtUtc > utc);
                if (campaign == null || !await db.UserPets.AnyAsync(p => p.UserId == user && p.Active && !p.Deleted && (campaign.PetTypeId == null || p.PetId == campaign.PetTypeId))) return false;
                if (campaign.Kind == NotificationCampaignKind.SeasonalHealth) return true;
                if (campaign.HolidayFrom == null || campaign.HolidayTo == null || campaign.HolidayFrom <= today) return false;
                var until = campaign.HolidayTo.Value.AddDays(1);
                if (await db.PansionReserves.AnyAsync(r => r.BookerId == user && !r.IsCancel && r.FromDate < until && r.ToDate > campaign.HolidayFrom)) return false;
                var visitedSince = utc.AddDays(-90);
                return await db.PansionReserves.AnyAsync(r => r.BookerId == user && r.IsReserved && !r.IsCancel) ||
                    await db.UserActivityEvents.AnyAsync(e => e.UserId == user && e.Type == "screen" && e.Screen.StartsWith("/pansion/") && e.CreateDate >= visitedSince);
            }
            return false;
        }
    }
}
