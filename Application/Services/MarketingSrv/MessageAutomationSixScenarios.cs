using Entities.Entities.NotificationWorkflowField;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv
{
    public partial class MessageAutomationService
    {
        private async Task CollectSixScenariosAsync(DateTime now, CancellationToken ct)
        {
            var utc = _clock.GetUtcNow().UtcDateTime;
            var tehran = _clock.GetUtcNow().ToOffset(TimeSpan.FromMinutes(210)).DateTime;
            var coachRows = await _context.CoachReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && r.Status == 1 && r.OwnerDecision == 2 && r.SessionCount > 1 && r.DailyPrice == null && r.DoDate <= now)
                .Select(r => new { r.Id, r.BookerId, r.UserPetId, r.CoachId, r.Coach.OwnerId, r.AssigneeUserId, Pet = r.UserPet.Name, Venue = r.Coach.Name, r.SessionCount, r.DoDate }).ToListAsync(ct);
            foreach (var r in coachRows)
            {
                var sessions = await _context.CoachTrainingSessions.Where(s => s.CoachReserveId == r.Id).ToListAsync(ct);
                var done = sessions.Count(s => !s.Cancelled && s.CompletedAtUtc != null);
                var anchor = sessions.Count > 0 ? sessions.Max(s => s.UpdatedAtUtc).ToLocalTime() : r.DoDate;
                if (done >= r.SessionCount && anchor <= now.AddHours(-2))
                    foreach (var actor in new[] { r.OwnerId, r.AssigneeUserId ?? r.OwnerId }.Distinct())
                        Add("PushAutomationPRV4", actor, "coach-course-completed:" + r.Id, "/operator", priority: 20,
                            valid: () => SixScenarioCurrentAsync(_context, "coach-course-completed:" + r.Id, actor),
                            tokens: new[] { r.Pet, sessions.Where(s => s.CompletedAtUtc != null).Max(s => s.ScheduledAt).ToString("HH:mm") });
                if (done >= r.SessionCount || anchor > now.AddDays(-10) || sessions.Any(s => !s.Cancelled && s.CompletedAtUtc == null && s.ScheduledAt >= now)) continue;
                if (await _context.CoachReserves.AnyAsync(n => n.BookerId == r.BookerId && n.UserPetId == r.UserPetId && n.CoachId == r.CoachId && n.Id != r.Id && !n.IsCancel && n.CreateDate > anchor, ct)) continue;
                Add("PushAutomationRES8Variant2", r.BookerId, $"coach-progress:{r.Id}:{done}:{anchor.Ticks}", "/reserve", marketing: true, priority: 40,
                    valid: () => SixScenarioCurrentAsync(_context, $"coach-progress:{r.Id}:{done}:{anchor.Ticks}", r.BookerId), tokens: new[] { r.Pet, r.Venue });
            }

            var events = await (from e in _context.PansionStayEvents.AsNoTracking()
                                join r in _context.PansionReserves on e.PansionReserveId equals r.Id
                                where !r.IsCancel && r.IsReserved && r.OwnerDecision == 2 && e.CreatedAtUtc >= utc.AddDays(-1)
                                select new { EventId = e.Id, e.Kind, e.ReportDate, ReserveId = r.Id, r.BookerId, Pet = r.UserPet.Name, Venue = r.Pansion.Name }).ToListAsync(ct);
            foreach (var e in events.Where(e => e.Kind == PansionStayEventKind.Arrival))
                Add("PushAutomationAFT10", e.BookerId, "stay-event:" + e.EventId, "/care-updates", priority: 5,
                    valid: () => SixScenarioCurrentAsync(_context, "stay-event:" + e.EventId, e.BookerId), tokens: new[] { e.Pet, e.Venue });
            if (tehran.Hour >= 19 && MarketingQuietHours.IsPushAllowed(tehran))
                foreach (var group in events.Where(e => e.Kind == PansionStayEventKind.DailyReport && e.ReportDate == tehran.Date).GroupBy(e => e.BookerId))
                {
                    var key = "stay-digest:" + MessageAutomationRules.DateKey(tehran);
                    Add("PushAutomationAFT10Variant2", group.Key, key, "/care-updates", priority: 15,
                        valid: () => SixScenarioCurrentAsync(_context, key, group.Key), tokens: new[] { group.Count() == 1 ? group.First().Pet : "پت‌هات", group.Select(x => x.Venue).Distinct().Count() == 1 ? group.First().Venue : "پانسیون‌ها" });
                }

            if (tehran.Hour >= 18 && tehran.Hour < 21)
            {
                var missing = await (from r in _context.PansionReserves.AsNoTracking()
                                     where r.IsReserved && !r.IsCancel && r.StatusId == 47 && r.OwnerDecision == 2 && r.FromDate.Value.Date <= tehran.Date && r.ToDate.Value.Date >= tehran.Date &&
                                         _context.PansionStayEvents.Any(e => e.PansionReserveId == r.Id && e.Kind == PansionStayEventKind.Arrival) &&
                                         !_context.PansionStayEvents.Any(e => e.PansionReserveId == r.Id && e.Kind == PansionStayEventKind.DailyReport && e.ReportDate == tehran.Date)
                                     select new { r.Id, OwnerId = r.Pansion.Provider.UserId }).ToListAsync(ct);
                foreach (var group in missing.GroupBy(r => r.OwnerId))
                    Add("PushAutomationPansionReportRequest", group.Key, "stay-report-request:" + MessageAutomationRules.DateKey(tehran), "/operator", marketing: true, priority: 45,
                        valid: () => SixScenarioCurrentAsync(_context, "stay-report-request:" + MessageAutomationRules.DateKey(tehran), group.Key), tokens: new[] { group.Count().ToString() });
            }

            var resolutions = await (from resolution in _context.OrderDeliveryResolutions.AsNoTracking()
                                     join order in _context.ProductOrders on resolution.ProductOrderId equals order.Id
                                     where resolution.ResolvedAtUtc >= utc.AddDays(-2) && !order.Deleted && order.IsPaid && order.UserReceivedDate == resolution.ReportedAt
                                     select new { resolution.Id, resolution.Result, order.UserId, order.OrderCode, OrderId = order.Id }).ToListAsync(ct);
            foreach (var r in resolutions)
                Add("PushAutomationAFT7Variant2", r.UserId, "delivery-resolution:" + r.Id, "/reserve/order-" + Uri.EscapeDataString(r.OrderId), priority: 5,
                    valid: () => SixScenarioCurrentAsync(_context, "delivery-resolution:" + r.Id, r.UserId), tokens: new[] { r.OrderCode, r.Result });

            var campaigns = await _context.NotificationCampaigns.AsNoTracking().Where(c => c.Active && c.ApprovedAtUtc != null && c.StartsAtUtc <= utc && c.EndsAtUtc > utc).OrderBy(c => c.Id).ToListAsync(ct);
            foreach (var campaign in campaigns)
            {
                if (campaign.Kind == NotificationCampaignKind.BoardingHoliday && campaign.HolidayFrom <= tehran.Date) continue;
                var pets = await _context.UserPets.AsNoTracking().Where(p => p.Active && !p.Deleted && (campaign.PetTypeId == null || p.PetId == campaign.PetTypeId))
                    .Select(p => new { p.Id, p.UserId, p.Name }).ToListAsync(ct);
                foreach (var pet in pets.GroupBy(p => p.UserId).Select(g => g.OrderBy(p => p.Id).First()))
                {
                    var key = "campaign:" + campaign.Id;
                    if (!await SixScenarioCurrentAsync(_context, key, pet.UserId)) continue;
                    var text = campaign.Title + ": " + campaign.Body.Replace("{pet}", pet.Name);
                    Add(campaign.Kind == NotificationCampaignKind.BoardingHoliday ? "PushAutomationRES9" : "PushAutomationCAR3", pet.UserId, key,
                        campaign.Kind == NotificationCampaignKind.BoardingHoliday ? "/pansion" : "/pet", marketing: true, priority: 60,
                        valid: () => SixScenarioCurrentAsync(_context, key, pet.UserId), tokens: new[] { text });
                }
            }
            await CollectNextWeekCapacityAsync(tehran, ct);
        }

        private Task<bool> SixScenarioCurrentAsync(Application.Common.Interface.IDataBaseContext db, string key, long user) =>
            Workflows.SixScenarioEligibility.IsCurrentAsync(db, key, user, _clock.GetUtcNow());

        private async Task CollectNextWeekCapacityAsync(DateTime tehran, CancellationToken ct)
        {
            if (_capacity == null || tehran.DayOfWeek != DayOfWeek.Thursday || tehran.Hour < 10 || tehran.Hour >= 12) return;
            var nextSaturday = tehran.Date.AddDays(2);
            var batch = (tehran.Hour - 10) * 12 + tehran.Minute / 5;
            var venues = new List<(string Kind, long Id, long Owner)>();
            venues.AddRange((await _context.Clinics.Where(v => v.Active && v.Approved && v.ShowToSite && !v.Deleted).Select(v => new { v.Id, v.OwnerId }).ToListAsync(ct)).Select(v => ("clinic", v.Id, v.OwnerId)));
            venues.AddRange((await _context.Coaches.Where(v => v.Active && v.Approved && v.ShowToSite && !v.Deleted).Select(v => new { v.Id, v.OwnerId }).ToListAsync(ct)).Select(v => ("coach", v.Id, v.OwnerId)));
            venues.AddRange((await _context.Groomers.Where(v => v.Active && v.Approved && v.ShowToSite && !v.Deleted).Select(v => new { v.Id, v.OwnerId }).ToListAsync(ct)).Select(v => ("groomer", v.Id, v.OwnerId)));
            var budget = System.Diagnostics.Stopwatch.StartNew();
            foreach (var venue in venues.Where(v => v.Id % 24 == batch).OrderBy(v => v.Kind).ThenBy(v => v.Id))
            {
                if (budget.Elapsed > TimeSpan.FromSeconds(45)) break;
                var key = $"capacity-week:{venue.Kind}:{venue.Id}:{MessageAutomationRules.DateKey(nextSaturday)}";
                var suffix = "notification_event=" + Uri.EscapeDataString(key);
                if (await _context.PushNotifications.AnyAsync(n => n.UserId == venue.Owner && n.Token5.EndsWith(suffix), ct)) continue;
                if (await _capacity.HasAvailabilityAsync(venue.Kind, venue.Id, nextSaturday, ct) == false)
                    Add("PushAutomationPRV10", venue.Owner, key, "/operator", marketing: true, priority: 40,
                        valid: async () => await SixScenarioCurrentAsync(_context, key, venue.Owner) && await _capacity.HasAvailabilityAsync(venue.Kind, venue.Id, nextSaturday, ct) == false);
            }
        }
    }
}
