using Application.Common.Helpers;
using Application.Common.Enumerable.Code;
using Application.Services.MarketingSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationAutomationSrv
{
    public sealed class ReservationAutomationService
    {
        private readonly IDataBaseContext _db;
        private readonly ReservationAutomationSource _source;
        private readonly ILogger<ReservationAutomationService> _logger;
        public ReservationAutomationService(IDataBaseContext db, ReservationAutomationSource source, ILogger<ReservationAutomationService> logger)
        { _db = db; _source = source; _logger = logger; }

        public async Task<int> RunAsync(CancellationToken ct = default)
        {
            var settings = await _db.ReservationAutomationSettings.AsNoTracking().SingleOrDefaultAsync(ct);
            if (settings?.Enabled != true || !settings.PrimaryAdminId.HasValue || !settings.BackupAdminId.HasValue) return 0;
            var now = DateTime.Now;
            var rules = await _db.ReservationAutomationRules.AsNoTracking().Where(x => x.Enabled).ToListAsync(ct);
            var rows = await _source.LoadAsync(settings.ActivatedAt, ct);
            var count = 0;
            foreach (var r in rows.OrderBy(x => x.CreatedAt))
            {
                ct.ThrowIfCancellationRequested();
                if (count >= 100) break;
                try
                {
                    await ObserveNativeStartAsync(r, settings.ActivatedAt, ct);
                    var fact = await ReservationAutomationEligibility.ReadFactAsync(_db, r, ct);
                    foreach (var rule in rules.Where(x => x.Service == r.Service))
                    {
                        var anchor = await ReservationAutomationEligibility.AnchorAsync(_db, r, fact, rule.Scenario, ct);
                        if (anchor.HasValue && anchor >= settings.ActivatedAt && anchor <= now)
                            count += await ProcessAsync(settings, r, rule.Scenario, anchor.Value, rule, ct);
                    }
                    count += await NoticesAsync(settings, r, fact, now, ct);
                    await CloseStaleAsync(r, fact, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex) { _logger.LogError(ex, "Reservation automation failed for {Kind}:{Id}", r.Kind, r.ReserveId); }
            }
            return count;
        }

        private async Task ObserveNativeStartAsync(ReservationAutomationSnapshot r, DateTime activatedAt, CancellationToken ct)
        {
            if (r.Kind == "trip" || !r.NativeStartedAt.HasValue || r.NativeStartedAt < activatedAt || r.IsCancelled || r.DoneAt != null) return;
            await using var tx = await _db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await _db.AcquireTransactionLockAsync($"reservation-automation:{r.Kind}:{r.ReserveId}", cancellationToken: ct);
            var current = await _source.FindAsync(r.Kind, r.ReserveId, ct);
            if (current == null || current.Revision != r.Revision || current.IsCancelled || !current.NativeStartedAt.HasValue) return;
            var fact = await _db.ReservationAutomationFacts.AsTracking().SingleOrDefaultAsync(x => x.Kind == r.Kind && x.ReserveId == r.ReserveId && x.Revision == r.Revision, ct);
            if (fact != null) await _db.Entry(fact).ReloadAsync(ct);
            else
            {
                fact = new ReservationAutomationFact { Kind = r.Kind, ReserveId = r.ReserveId, Revision = r.Revision };
                _db.ReservationAutomationFacts.Add(fact);
            }
            fact.StartedAt ??= current.NativeStartedAt;
            fact.UpdatedAt = DateTime.Now;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        private async Task<int> NoticesAsync(ReservationAutomationSetting settings, ReservationAutomationSnapshot r, ReservationAutomationFact f, DateTime now, CancellationToken ct)
        {
            var notices = new List<(string Key, DateTime At)>();
            if (r.IsPaid && !r.IsCancelled)
            {
                if (r.PaidAt.HasValue) notices.Add(("payment_success", r.PaidAt.Value));
                if (r.Decision is 0 or 2 && r.StartAt.HasValue)
                {
                    var confirmedAt = r.DecisionAt > r.ScheduleChangedAt ? r.DecisionAt : r.ScheduleChangedAt ?? r.DecisionAt;
                    if (confirmedAt.HasValue)
                    {
                        notices.Add(("time_confirmed_provider", confirmedAt.Value));
                        notices.Add(("time_confirmed_customer", confirmedAt.Value));
                    }
                    if (r.DoneAt == null)
                    {
                        notices.Add(("day_before_provider", r.StartAt.Value.AddHours(-24)));
                        notices.Add(("day_before_customer", r.StartAt.Value.AddHours(-24)));
                        notices.Add(("two_hours_provider", r.StartAt.Value.AddHours(-2)));
                        notices.Add(("two_hours_customer", r.StartAt.Value.AddHours(-2)));
                    }
                }
                if (f?.StartedAt is { } started) notices.Add(("service_started", started));
            }
            if (f?.DisputedAt is { } disputed) notices.Add(("dispute_received", disputed));
            if (f?.ResolvedAt is { } resolved) notices.Add(("resolved_customer", resolved));
            var count = 0;
            foreach (var n in notices.Where(n => n.At >= settings.ActivatedAt && n.At <= now))
            {
                if (n.Key == "day_before_customer" && r.StartAt?.Date != now.Date.AddDays(1)) continue;
                if ((n.Key.StartsWith("day_before") || n.Key.StartsWith("two_hours")) &&
                    (r.StartAt <= now || now - n.At > TimeSpan.FromMinutes(n.Key.StartsWith("day_before") ? 1440 : 30))) continue;
                count += await ProcessAsync(settings, r, "notice." + n.Key, n.At, null, ct);
            }
            return count;
        }

        internal static string Revision(ReservationAutomationSnapshot r, DateTime anchor, string scenario = null) =>
            scenario is "dispute" or "notice.payment_success" or "notice.dispute_received" or "notice.resolved_customer"
                ? "event:" + anchor.Ticks : r.Revision + ":" + (scenario == "payment" ? r.CreatedAt : anchor).Ticks;

        public async Task QueueCoachCompletionAsync(long id)
        {
            var r = await _source.FindAsync("coach", id, default);
            if (r?.DoneAt is not DateTime done || !r.FinalAmount.HasValue)
            {
                _logger.LogWarning("Completed coach booking {ReserveId} has no receipt details.", id);
                return;
            }
            var settings = await _db.ReservationAutomationSettings.AsNoTracking().SingleOrDefaultAsync();
            var count = await QueueDueStageAsync(settings, r, "customer_complete", done, null, default);
            await _db.SaveChangesAsync();
            if (count < 2)
                _logger.LogWarning("Queued {Count} receipt channels for coach booking {ReserveId}. Check the booker and channel settings.", count, id);
        }

        private async Task<int> ProcessAsync(ReservationAutomationSetting settings, ReservationAutomationSnapshot r, string scenario,
            DateTime anchor, ReservationAutomationRule rule, CancellationToken ct)
        {
            if (rule != null && DateTime.Now < anchor.AddMinutes(rule.InitialMinutes)) return 0;
            await using var tx = await _db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            if (scenario == "payment")
                await _db.AcquireTransactionLockAsync(MarketingPushPolicy.UserLockKey(r.CustomerId), cancellationToken: ct);
            await _db.AcquireTransactionLockAsync($"reservation-automation:{r.Kind}:{r.ReserveId}", cancellationToken: ct);
            var current = await _source.FindAsync(r.Kind, r.ReserveId, ct);
            if (current == null || current.Revision != r.Revision || (scenario == "payment" && current.CustomerId != r.CustomerId))
                return 0;
            if (current.IsCancelled && scenario is not ("dispute" or "notice.dispute_received" or "notice.resolved_customer") &&
                await _db.Set<ReservationNoShow>().AnyAsync(x => x.Kind == current.Kind && x.ReserveId == current.ReserveId, ct))
                return 0;
            if (!await _db.ReservationAutomationSettings.AnyAsync(x => x.Enabled, ct)) return 0;
            if (rule != null)
            {
                var currentFact = await ReservationAutomationEligibility.ReadFactAsync(_db, current, ct);
                var currentAnchor = await ReservationAutomationEligibility.AnchorAsync(_db, current, currentFact, scenario, ct);
                if (currentAnchor != anchor || !await _db.ReservationAutomationRules.AnyAsync(x => x.Id == rule.Id && x.Enabled, ct)) return 0;
            }
            var count = await QueueDueStageAsync(settings, current, scenario, anchor, rule, ct);
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return count;
        }

        private async Task<int> QueueDueStageAsync(ReservationAutomationSetting settings, ReservationAutomationSnapshot r, string scenario,
            DateTime anchor, ReservationAutomationRule rule, CancellationToken ct)
        {
            var revision = Revision(r, anchor, scenario);
            var item = await _db.ReservationAutomationCases.AsTracking().SingleOrDefaultAsync(x => x.Kind == r.Kind && x.ReserveId == r.ReserveId && x.Revision == revision && x.Scenario == scenario, ct);
            if (item != null) await _db.Entry(item).ReloadAsync(ct);
            if (item?.ClosedAt != null) return 0;
            if (item == null)
            {
                item = new ReservationAutomationCase { Kind = r.Kind, ReserveId = r.ReserveId, Revision = revision, Scenario = scenario,
                    AnchorAt = anchor, LastSeenAt = DateTime.Now };
                _db.ReservationAutomationCases.Add(item);
                await _db.SaveChangesAsync(ct);
            }
            item.LastSeenAt = DateTime.Now;
            item.PrimaryAdminId ??= settings?.PrimaryAdminId;
            item.BackupAdminId ??= settings?.BackupAdminId;
            var stages = rule == null ? new[] { 0 } : new[] { rule.InitialMinutes, rule.ReminderMinutes, rule.AdminMinutes, rule.BackupMinutes };
            var due = stages.Select((minutes, stage) => new { minutes, stage }).Where(x => anchor.AddMinutes(x.minutes) <= DateTime.Now).Select(x => x.stage).LastOrDefault();
            // The first payment reminder remains eligible until the admin stage begins.
            if (scenario == "payment" && due == 1) due = 0;
            if (due == 3)
            {
                if (item.AcknowledgedAt != null) return 0;
                var primarySent = await _db.ReservationAutomationDeliveries.Where(x => x.CaseId == item.Id && x.Stage == 2 && x.CompletedAt != null)
                    .Select(x => (DateTime?)x.CreatedAt).MinAsync(ct);
                if (!primarySent.HasValue) due = 2;
                else if (DateTime.Now < primarySent.Value.AddMinutes(rule.BackupMinutes - rule.AdminMinutes))
                    return 0;
            }
            var adminActor = !scenario.StartsWith("notice.") && ReservationAutomationCatalog.Actors[scenario] == "admin";
            long? recipient = due == 3 ? item.BackupAdminId : due >= 2 || adminActor ? item.PrimaryAdminId :
                scenario.StartsWith("notice.") ? (scenario.EndsWith("provider") ? r.ProviderId : r.CustomerId) :
                ReservationAutomationCatalog.Actors[scenario] == "provider" ? r.ProviderId : r.CustomerId;
            if (!recipient.HasValue) return 0;
            var key = scenario.StartsWith("notice.") ? scenario : scenario + "." + new[] { "initial", "reminder", "admin", "backup" }[due];
            var templates = r.Kind == "coach" && key == "customer_complete.initial"
                ? (Sms: "CoachReserveFinalAmount", Push: "PushCoachReserveFinalAmount")
                : ReservationAutomationCatalog.Templates[key];
            if (scenario == "customer_complete" && due < 2 && ReservationAutomationEligibility.VenueReviewAmount(r).HasValue)
            {
                var smsConfigured = await _db.MessageTypes.AnyAsync(t => t.Label == "ReserveVenueFinalAmount" &&
                    _db.SmsSettings.Any(s => s.SmsTypeId == t.Id), ct);
                templates = (smsConfigured ? "ReserveVenueFinalAmount" : templates.Sms, "PushReserveVenueFinalAmount");
            }
            var count = 0;
            foreach (var channel in new[] { "sms", "push" })
            {
                if (!ReservationAutomationGuard.AllowsChannel(scenario, channel)) continue;
                if (await _db.ReservationAutomationDeliveries.AnyAsync(x => x.CaseId == item.Id && x.Stage == due && x.UserId == recipient && x.Channel == channel, ct)) continue;
                if (scenario == "provider_accept" && due == 0) continue;
                count += await QueueAsync(item, due, recipient.Value, channel, channel == "sms" ? templates.Sms : templates.Push, r, ct);
            }
            return count;
        }

        private async Task<int> QueueAsync(ReservationAutomationCase item, int stage, long userId, string channel, string label,
            ReservationAutomationSnapshot r, CancellationToken ct)
        {
            var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == userId && !x.Deleted && !x.Locked, ct);
            if (user == null) return 0;
            if (ReservationAutomationGuard.QuietRestricted(item.Scenario, stage, r.Service) && !ReservationAutomationGuard.ChannelOpen(channel)) return 0;
            var delivery = new ReservationAutomationDelivery { CaseId = item.Id, Stage = stage, UserId = userId, Channel = channel, Label = label, CreatedAt = DateTime.Now };
            var notice = item.Scenario.StartsWith("notice.");
            var admin = !notice && (stage >= 2 || ReservationAutomationCatalog.Actors[item.Scenario] == "admin");
            var provider = !admin && (notice ? item.Scenario.EndsWith("provider") : ReservationAutomationCatalog.Actors[item.Scenario] == "provider");
            var target = admin ? "/reservation-automation?caseId=" + item.Id : provider
                ? r.Kind switch { "clinic" => "/clinicProfile/reserves", "coach" => "/coachProfile/reserves", "groomer" => "/groomerProfile/reserves", "pansion" => "/pansionProfile/pansionReserve", "trip" => "/transportation/driver", _ => "/operator" }
                : r.Kind switch { "clinic" => "/clinic/reserve-center-" + r.ReserveId, "coach" => "/coach/reserve-center-" + r.ReserveId, "groomer" => "/groomer/reserve-" + r.ReserveId, "pansion" => "/pansion/reserve-" + r.ReserveId, "trip" => "/trip/" + r.ReserveId, _ => "/reserve" };
            if (stage < 2 && item.Scenario == "customer_complete" && ReservationAutomationEligibility.VenueReviewAmount(r).HasValue)
                target += "?finalAmountReview=1";
            DateTime? proposed = null;
            if (item.Scenario == "customer_time")
            {
                proposed = await _db.ReservationTimeChanges.Where(x => x.Kind == r.Kind && x.ReserveId == r.ReserveId && x.Status == "pending" && x.RequestedAt == item.AnchorAt)
                    .Select(x => (DateTime?)x.ProposedStart).FirstOrDefaultAsync(ct);
                if (!proposed.HasValue) return 0;
            }
            var tokens = Tokens(label, r, item, user.FirstName, target, channel, proposed);
            if (item.Scenario == "notice.dispute_received")
            {
                var disputeCase = await _db.ReservationAutomationCases.Where(x => x.Kind == r.Kind && x.ReserveId == r.ReserveId && x.Scenario == "dispute" && x.AnchorAt == item.AnchorAt)
                    .Select(x => (long?)x.Id).FirstOrDefaultAsync(ct);
                if (!disputeCase.HasValue) return 0;
                tokens[3] = disputeCase.Value.ToString();
            }
            if (channel == "sms")
            {
                if (string.IsNullOrWhiteSpace(user.Mobile)) return 0;
                var type = await _db.MessageTypes.AsNoTracking().FirstOrDefaultAsync(x => x.Label == label, ct);
                if (type == null || !await _db.SmsSettings.AnyAsync(x => x.SmsTypeId == type.Id, ct)) return 0;
                var sms = new Sms { SmsTypeId = type.Id, Receptor = user.Mobile, CreateDate = DateTime.Now, SendDate = DateTime.Now,
                    Token1 = tokens[0], Token2 = tokens[1], Token3 = tokens[2], Token4 = tokens[3], Token5 = tokens[4],
                    Body = label == "ReserveVenueFinalAmount" ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "مبلغ نهایی رزرو {0} در {3}، {1} تومان است. لطفاً مبلغ را بررسی کنید. {4}", tokens) : type.Body };
                _db.Smses.Add(sms);
                await _db.SaveChangesAsync(ct);
                delivery.SmsId = sms.Id;
            }
            else
            {
                var pattern = await _db.PushPatterns.AsNoTracking().Where(x => x.PushType.Label == label && x.IsActive).OrderBy(x => x.Id).FirstOrDefaultAsync(ct);
                if (pattern == null || await _db.PushSettings.AnyAsync(x => x.PushPatternId == pattern.Id && !x.IsEnabled, ct)) return 0;
                if (label == nameof(PushTypeEnum.PushUnpaidReserve) &&
                    await PaymentReminderRules.RecentUnpaidPushes(_db, userId, DateTime.Now)
                        .AnyAsync(push => push.Status == null || push.Status == true || push.AttemptCount > 0, ct))
                    return 0;
                var push = new PushNotification { UserId = userId, PushPatternId = pattern.Id, CreateDate = DateTime.Now, SendDate = DateTime.Now,
                    Token1 = tokens[0], Token2 = tokens[1], Token3 = tokens[2], Token4 = tokens[3], Token5 = tokens[4] };
                _db.PushNotifications.Add(push);
                await _db.SaveChangesAsync(ct);
                delivery.PushNotificationId = push.Id;
            }
            delivery.CompletedAt = DateTime.Now;
            _db.ReservationAutomationDeliveries.Add(delivery);
            return 1;
        }

        private static string[] Tokens(string label, ReservationAutomationSnapshot r, ReservationAutomationCase item, string firstName, string path, string channel, DateTime? proposed)
        {
            var url = channel == "sms" ? (path.StartsWith("/reservation-automation") ? "https://panel.pastil.pet" : "https://app.pastil.pet") + path : path;
            var time = (proposed ?? r.StartAt)?.ToJalaliDateTime() ?? "تعیین‌نشده";
            var deadline = r.ApprovalDeadline?.ToJalaliDateTime() ?? "مهلت مقرر";
            var reserveCode = string.IsNullOrWhiteSpace(r.ReserveCode) ? ReservationPublicCode.Missing : r.ReserveCode;
            var reason = ReservationAutomationCatalog.Names.GetValueOrDefault(item.Scenario, item.Scenario);
            return label switch
            {
                "CoachReserveFinalAmount" or "PushCoachReserveFinalAmount" =>
                    new[] { reserveCode, r.FinalAmount.Value.ToString("#,0.##", System.Globalization.CultureInfo.InvariantCulture), "", "", url },
                "ReserveVenueFinalAmount" or "PushReserveVenueFinalAmount" =>
                    new[] { reserveCode, ReservationAutomationEligibility.VenueReviewAmount(r).Value.ToString("#,0.##",
                        System.Globalization.CultureInfo.InvariantCulture), "", r.Name, url },
                "ProviderReserveDecisionReminder" => new[] { r.Name, reserveCode, deadline, "", url },
                "ProviderReserveCompletionReminder" => new[] { r.Name, reserveCode, "", "", url },
                "UnpaidReserveReminder" => new[] { firstName, "", "", "", url },
                "UserReserveDayBefore" => new[] { r.Name, r.StartAt?.ToString("HH:mm"), r.Name, "", url },
                "PushAutomationPRV1" => new[] { r.Pet, time, deadline, "", url },
                "PushAutomationPRV4" => new[] { r.Pet, r.StartAt?.ToString("HH:mm"), "", "", url },
                "PushAutomationRES4" or "PushAutomationRES4DayBefore" => new[] { r.Pet, r.Name, r.StartAt?.ToString("HH:mm"), "", url },
                "PushAutomationAdminEscalation" => new[] { r.Name, reserveCode, reason, "", url },
                "PushUnpaidReserve" => new[] { r.Name, url, "", "", url },
                _ => new[] { reserveCode, r.Name, time, item.Id.ToString(), url }
            };
        }

        private async Task CloseStaleAsync(ReservationAutomationSnapshot r, ReservationAutomationFact fact, CancellationToken ct)
        {
            var cases = await _db.ReservationAutomationCases.AsTracking().Where(x => x.Kind == r.Kind && x.ReserveId == r.ReserveId && x.ClosedAt == null && !x.Scenario.StartsWith("notice.")).ToListAsync(ct);
            foreach (var c in cases)
            {
                var anchor = await ReservationAutomationEligibility.AnchorAsync(_db, r, fact, c.Scenario, ct);
                if (!anchor.HasValue || c.Revision != Revision(r, anchor.Value, c.Scenario)) c.ClosedAt = DateTime.Now;
            }
            await _db.SaveChangesAsync(ct);
        }
    }
}
