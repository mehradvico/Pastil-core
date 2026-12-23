using Application.Common.Security;
using Application.Services.MarketingSrv;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationAutomationSrv
{
    public static class ReservationAutomationGuard
    {
        internal static bool AllowsChannel(string scenario, string channel) => scenario != "payment" || channel != "sms";

        public static async Task<bool> TryClaimAsync(IDataBaseContext db, long? smsId = null, long? pushId = null,
            int pushAttempt = 0, long? unpaidReminderUserId = null)
        {
            var found = await db.ReservationAutomationDeliveries.AsNoTracking()
                .FirstOrDefaultAsync(x => (smsId.HasValue && x.SmsId == smsId) || (pushId.HasValue && x.PushNotificationId == pushId));
            if (found == null && !unpaidReminderUserId.HasValue)
            {
                if (!smsId.HasValue) return true;
                return await db.Smses.Where(s => s.Id == smsId.Value && !s.IsSend && s.Status == null)
                    .ExecuteUpdateAsync(set => set.SetProperty(s => s.IsSend, true)) == 1;
            }
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable);
            var lockKey = unpaidReminderUserId.HasValue
                ? MarketingPushPolicy.UserLockKey(unpaidReminderUserId.Value)
                : "reservation-automation:delivery:" + found.Id;
            await db.AcquireTransactionLockAsync(lockKey);
            var delivery = found == null ? null : await db.ReservationAutomationDeliveries.AsTracking().SingleAsync(x => x.Id == found.Id);
            if (delivery != null) await db.Entry(delivery).ReloadAsync();
            var marker = smsId.HasValue ? "sms-attempt" : "push-attempt:" + pushAttempt;
            if ((smsId.HasValue && delivery?.AttemptedAt != null) || delivery?.Error == marker) return false;
            if (smsId.HasValue)
            {
                var claimed = await db.Smses.Where(s => s.Id == smsId.Value && !s.IsSend && s.Status == null)
                    .ExecuteUpdateAsync(set => set.SetProperty(s => s.IsSend, true)
                        .SetProperty(s => s.StatusText, "RESERVATION_AUTOMATION_DELIVERY_CLAIMED"));
                if (claimed == 0) return false;
            }
            else
            {
                var push = await db.PushNotifications.AsTracking().SingleOrDefaultAsync(x => x.Id == pushId &&
                    x.AttemptCount == pushAttempt && !x.IsSend && x.Status == null);
                if (push == null) return false;
                push.IsSend = true;
                push.StatusText = "RESERVATION_AUTOMATION_DELIVERY_CLAIMED";
                if (unpaidReminderUserId.HasValue && await PaymentReminderRules.RecentUnpaidPushes(db, unpaidReminderUserId.Value, DateTime.Now)
                    .AnyAsync(other => other.Id != push.Id &&
                        (other.Status == true || other.AttemptCount > 0 || (other.IsSend && other.Status == null))))
                {
                    push.Status = false;
                    push.StatusText = "UNPAID_RESERVATION_REMINDER_SUPPRESSED";
                    push.NextAttemptDate = null;
                    await db.SaveChangesAsync();
                    await tx.CommitAsync();
                    return false;
                }
            }
            if (delivery != null)
            {
                delivery.AttemptedAt = DateTime.Now;
                delivery.Error = marker;
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return true;
        }

        public static bool QuietRestricted(string scenario, int stage, string service) =>
            service is not ("taxi" or "homevet") &&
            !(service == "training" && scenario == "customer_complete" && stage == 0) &&
            (scenario.StartsWith("notice.day_before") || (stage < 2 && scenario is "customer_time" or "customer_complete"));

        public static bool ChannelOpen(string channel) => channel == "sms"
            ? Application.Services.MarketingSrv.MarketingQuietHours.IsSmsAllowed(Application.Services.MarketingSrv.MarketingQuietHours.TehranNow())
            : Application.Services.MarketingSrv.MarketingQuietHours.IsPushAllowed(Application.Services.MarketingSrv.MarketingQuietHours.TehranNow());

        public static async Task<bool> DeferAsync(IDataBaseContext db, long? smsId = null, long? pushId = null)
        {
            var delivery = await db.ReservationAutomationDeliveries.AsNoTracking()
                .FirstOrDefaultAsync(x => (smsId.HasValue && x.SmsId == smsId) || (pushId.HasValue && x.PushNotificationId == pushId));
            if (delivery == null || ChannelOpen(delivery.Channel)) return false;
            var c = await db.ReservationAutomationCases.AsNoTracking().SingleOrDefaultAsync(x => x.Id == delivery.CaseId);
            if (c == null) return false;
            var r = await new ReservationAutomationSource(db).FindAsync(c.Kind, c.ReserveId, default);
            return r != null && QuietRestricted(c.Scenario, delivery.Stage, r.Service);
        }

        public static async Task<bool> OwnsAsync(IDataBaseContext db, string kind, long id, CancellationToken ct)
        {
            var settings = await db.ReservationAutomationSettings.AsNoTracking().SingleOrDefaultAsync(ct);
            if (settings?.Enabled != true) return false;
            var r = await new ReservationAutomationSource(db).FindAsync(kind, id, ct);
            return r != null && (r.CreatedAt >= settings.ActivatedAt || r.PaidAt >= settings.ActivatedAt ||
                r.DecisionAt >= settings.ActivatedAt || r.ScheduleChangedAt >= settings.ActivatedAt ||
                r.DoneAt >= settings.ActivatedAt || r.CancelledAt >= settings.ActivatedAt ||
                r.NativeStartedAt >= settings.ActivatedAt ||
                await db.ReservationTimeChanges.AnyAsync(x => x.Kind == kind && x.ReserveId == id && x.RequestedAt >= settings.ActivatedAt, ct) ||
                await db.ReservationRefundRequests.AnyAsync(x => x.Kind == kind && x.ReserveId == id &&
                    (x.CreatedAt >= settings.ActivatedAt || x.DecidedAt >= settings.ActivatedAt), ct) ||
                await db.ReservationAutomationFacts.AnyAsync(x =>
                    x.Kind == kind && x.ReserveId == id && x.UpdatedAt >= settings.ActivatedAt, ct)) &&
                await db.ReservationAutomationRules.AnyAsync(x => x.Service == r.Service && x.Enabled, ct);
        }

        public static async Task<bool> AllowAsync(IDataBaseContext db, long? smsId = null, long? pushId = null, CancellationToken ct = default)
        {
            var delivery = await db.ReservationAutomationDeliveries.AsNoTracking()
                .FirstOrDefaultAsync(x => (smsId.HasValue && x.SmsId == smsId) || (pushId.HasValue && x.PushNotificationId == pushId), ct);
            if (delivery == null) return true;
            if (!await db.Users.AnyAsync(x => x.Id == delivery.UserId && !x.Deleted && !x.Locked, ct)) return false;
            var c = await db.ReservationAutomationCases.AsNoTracking().SingleOrDefaultAsync(x => x.Id == delivery.CaseId, ct);
            if (c == null || !AllowsChannel(c.Scenario, delivery.Channel) || (c.Scenario == "payment" && delivery.Stage == 1))
                return false;
            var settings = await db.ReservationAutomationSettings.AsNoTracking().SingleOrDefaultAsync(ct);
            var completionReceipt = c.Kind == "coach" && c.Scenario == "customer_complete" && delivery.Stage == 0;
            var receiptSms = delivery.Label == "CoachReserveFinalAmount" && completionReceipt && smsId.HasValue;
            if ((c.ClosedAt != null && !receiptSms) || (delivery.Stage == 3 && c.AcknowledgedAt != null)) return false;
            if (!completionReceipt && settings?.Enabled != true) return false;
            var r = await new ReservationAutomationSource(db).FindAsync(c.Kind, c.ReserveId, ct);
            if (r == null) return false;
            var notice = c.Scenario.StartsWith("notice.");
            var admin = !notice && (delivery.Stage >= 2 || ReservationAutomationCatalog.Actors[c.Scenario] == "admin");
            if (admin)
            {
                if (!await db.Users.AnyAsync(x => x.Id == delivery.UserId &&
                    SuperAdminIdentity.AdminRoleIds.Contains(x.RoleId), ct)) return false;
            }
            else
            {
                var provider = notice ? c.Scenario.EndsWith("provider") : ReservationAutomationCatalog.Actors[c.Scenario] == "provider";
                if (delivery.UserId != (provider ? r.ProviderId : r.CustomerId)) return false;
            }
            if (receiptSms)
                return r.IsPaid && !r.IsCancelled && r.DoneAt == c.AnchorAt && c.Revision == ReservationAutomationService.Revision(r, c.AnchorAt, c.Scenario);
            var f = await ReservationAutomationEligibility.ReadFactAsync(db, r, ct);
            if (!c.Scenario.StartsWith("notice."))
            {
                var anchor = await ReservationAutomationEligibility.AnchorAsync(db, r, f, c.Scenario, ct);
                if (!anchor.HasValue || c.Revision != ReservationAutomationService.Revision(r, anchor.Value, c.Scenario)) return false;
                if (completionReceipt) return r.IsPaid;
                var rule = await db.ReservationAutomationRules.AsNoTracking().SingleOrDefaultAsync(x => x.Service == r.Service && x.Scenario == c.Scenario && x.Enabled, ct);
                if (rule == null) return false;
                var offset = delivery.Stage switch { 0 => rule.InitialMinutes, 1 => rule.ReminderMinutes, 2 => rule.AdminMinutes, _ => rule.BackupMinutes };
                return DateTime.Now >= anchor.Value.AddMinutes(offset);
            }
            if (c.Revision != ReservationAutomationService.Revision(r, c.AnchorAt, c.Scenario)) return false;
            var key = c.Scenario.Substring("notice.".Length);
            if (key == "day_before_customer" && r.StartAt?.Date != DateTime.Now.Date.AddDays(1)) return false;
            return key switch
            {
                "dispute_received" => f?.DisputedAt != null,
                "resolved_customer" => f?.ResolvedAt != null,
                "service_started" => !r.IsCancelled && f?.StartedAt != null,
                "time_confirmed_provider" or "time_confirmed_customer" => !r.IsCancelled && r.IsPaid && r.Decision is 0 or 2,
                "day_before_provider" or "day_before_customer" or "two_hours_provider" or "two_hours_customer" =>
                    !r.IsCancelled && r.DoneAt == null && r.IsPaid && r.Decision is 0 or 2 && r.StartAt > DateTime.Now,
                _ => !r.IsCancelled && r.IsPaid
            };
        }
    }
}
