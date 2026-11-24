using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv
{
    // Also used by the existing push retry dispatcher: a failed delivery must not resurrect
    // a reminder after the appointment was cancelled/rescheduled or the order was received.
    public static class MessageAutomationDeliveryGuard
    {
        private sealed record Reservation(int Status, bool Reserved, bool Cancelled, int Decision, DateTime Start, DateTime? Revision, DateTime? Deadline);

        public static async Task<bool> IsCurrentAsync(IDataBaseContext context, PushNotification notification, Workflows.IUpcomingCapacityProbe capacity = null)
        {
            if (notification.Token5 == null) return true;
            var marker = "notification_event=";
            var index = notification.Token5.LastIndexOf(marker, StringComparison.Ordinal);
            if (index < 0) return true;
            var key = Uri.UnescapeDataString(notification.Token5[(index + marker.Length)..]);
            if (key.StartsWith("capacity-week:") && notification.AttemptCount > 0)
            {
                var details = key.Split(':');
                if (capacity == null || details.Length != 4 || !long.TryParse(details[2], out var venueId) ||
                    !DateTime.TryParseExact(details[3], "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var from) ||
                    await capacity.HasAvailabilityAsync(details[1], venueId, from) != false) return false;
            }
            if (key.StartsWith("coach-progress:") || key.StartsWith("coach-course-completed:") || key.StartsWith("stay-event:") || key.StartsWith("stay-digest:") || key.StartsWith("stay-report-request:") || key.StartsWith("delivery-resolution:") || key.StartsWith("campaign:") || key.StartsWith("capacity-week:"))
                return await Workflows.SixScenarioEligibility.IsCurrentAsync(context, key, notification.UserId);
            var parts = key.Split(':');
            if (parts.Length < 2) return true;
            if (parts[0] == "order")
            {
                var order = await context.ProductOrders.AsNoTracking().Where(o => o.Id == parts[1])
                    .Select(o => new { o.IsPaid, o.Deleted, o.ProductOrderStateId, o.ProductOrderStatusId, o.UserReceived }).FirstOrDefaultAsync();
                if (order == null || order.Deleted || !order.IsPaid || order.ProductOrderStateId == (long)Application.Common.Enumerable.ProductOrderStateEnum.ProductOrderState_Canceled) return false;
                if (key.Contains(":ask-receipt")) return order.UserReceived == null && order.ProductOrderStatusId == 17;
                if (key.Contains(":not-received")) return order.UserReceived == false && !await context.OrderDeliveryResolutions.AnyAsync(r => r.ProductOrderId == parts[1] &&
                    context.ProductOrders.Any(o => o.Id == parts[1] && o.UserReceivedDate == r.ReportedAt));
                if (key.Contains(":prepare") || key.Contains(":late")) return order.ProductOrderStatusId == 15;
                if (key.Contains(":post-shipped")) return order.ProductOrderStatusId == 17;
                return true;
            }
            if (!long.TryParse(parts[1], out var id)) return true;
            if (parts[0] == "pansion")
            {
                var p = await context.PansionReserves.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new { x.IsReserved, x.IsCancel, x.OwnerDecision, x.OwnerApprovalDeadline, x.FromDate, x.ToDate }).FirstOrDefaultAsync();
                if (p == null || !p.IsReserved || p.IsCancel) return false;
                if (key.Contains(":decision")) return p.OwnerDecision == 1 && p.OwnerApprovalDeadline > DateTime.Now;
                if (p.OwnerDecision != 2) return false;
                var date = key.Contains(":departure") ? p.ToDate : p.FromDate;
                return date > DateTime.Now && (!long.TryParse(parts[^1], out var ticks) || ticks == date.Value.Ticks);
            }
            Reservation r = parts[0] switch
            {
                "clinic" => await context.ClinicReserves.AsNoTracking().Where(x => x.Id == id).Select(x => new Reservation(x.Status, x.IsReserved, x.IsCancel, x.OwnerDecision, x.DoDate, x.LastRescheduleDate, x.OwnerApprovalDeadline)).FirstOrDefaultAsync(),
                "coach" => await context.CoachReserves.AsNoTracking().Where(x => x.Id == id).Select(x => new Reservation(x.Status, x.IsReserved, x.IsCancel, x.OwnerDecision, x.DoDate, x.LastRescheduleDate, x.OwnerApprovalDeadline)).FirstOrDefaultAsync(),
                "groomer" => await context.GroomerReserves.AsNoTracking().Where(x => x.Id == id).Select(x => new Reservation(x.Status, x.IsReserved, x.IsCancel, x.OwnerDecision, x.DoDate, x.LastRescheduleDate, x.OwnerApprovalDeadline)).FirstOrDefaultAsync(),
                _ => null
            };
            if (parts[0] is not ("clinic" or "coach" or "groomer")) return true;
            if (r == null) return false;
            if (key.Contains(":cancelled") || key.Contains(":alternatives")) return r.Cancelled;
            if (!r.Reserved || r.Cancelled) return false;
            if (key.Contains(":completed") || key.Contains(":review")) return r.Status == 2;
            if (key.Contains(":decision") || key.Contains(":waiting")) return r.Status == 1 && r.Decision == 1 && r.Deadline > DateTime.Now;
            if (key.Contains(":complete-reminder") || key.Contains(":completion-admin")) return r.Status == 1;
            if (long.TryParse(parts[^1], out var revision) && revision != (r.Revision ?? r.Start).Ticks) return false;
            if (key.Contains(":online-start")) return r.Status == 1 && r.Decision == 2 && DateTime.Now <= r.Start.AddMinutes(10);
            return r.Status == 1 && r.Decision == 2 && r.Start > DateTime.Now;
        }
    }
}
