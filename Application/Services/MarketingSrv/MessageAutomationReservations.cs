using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Services.ReservationReviewSrv;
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
        private sealed record Reserve(string Kind, long Id, string ReserveCode, long UserId, long OwnerId, long? Assignee,
            string Venue, string Pet, DateTime Start, DateTime End, DateTime Created, DateTime? Paid,
            DateTime? Done, DateTime? Cancelled, DateTime? Deadline, bool IsReserved, bool IsCancel,
            bool CancelledByUser, int Decision, int Status, bool Online, double FinalAmount,
            bool Reviewed, DateTime? Rescheduled);

        private async Task CollectReservationsAsync(DateTime now, CancellationToken ct)
        {
            var from = now.AddDays(-4);
            var until = now.AddDays(2);
            var rows = new List<Reserve>();
            rows.AddRange(await _context.ClinicReserves.AsNoTracking()
                .Where(r => (r.IsReserved && !r.IsCancel && (r.OwnerDecision == 1 || (r.DoDate >= from && r.DoDate < until))) || r.DoneDate >= from || r.CancelDate >= from)
                .Select(r => new Reserve("clinic", r.Id, r.ReserveCode, r.BookerId, r.Clinic.OwnerId, r.AssigneeUserId,
                    r.Clinic.Name, r.UserPet.Name, r.DoDate, r.EndDate, r.CreateDate, r.PaidDate, r.DoneDate,
                    r.CancelDate, r.OwnerApprovalDeadline, r.IsReserved, r.IsCancel, r.CancelledByBooker,
                    r.OwnerDecision, r.Status, r.Mode == 37, r.FinalAmount ?? r.Price,
                    _context.ClinicComments.Any(c => c.ClinicReserveId == r.Id && c.UserId == r.BookerId), r.LastRescheduleDate)).ToListAsync(ct));
            rows.AddRange(await _context.CoachReserves.AsNoTracking()
                .Where(r => (r.IsReserved && !r.IsCancel && (r.OwnerDecision == 1 || (r.DoDate >= from && r.DoDate < until))) || r.DoneDate >= from || r.CancelDate >= from)
                .Select(r => new Reserve("coach", r.Id, r.ReserveCode, r.BookerId, r.Coach.OwnerId, r.AssigneeUserId,
                    r.Coach.Name, r.UserPet.Name, r.DoDate, r.EndDate, r.CreateDate, r.PaidDate, r.DoneDate,
                    r.CancelDate, r.OwnerApprovalDeadline, r.IsReserved, r.IsCancel, r.CancelledByBooker,
                    r.OwnerDecision, r.Status, r.Mode == 37, r.FinalAmount ?? r.Price,
                    _context.CoachComments.Any(c => c.CoachReserveId == r.Id && c.UserId == r.BookerId), r.LastRescheduleDate)).ToListAsync(ct));
            rows.AddRange(await _context.GroomerReserves.AsNoTracking()
                .Where(r => (r.IsReserved && !r.IsCancel && (r.OwnerDecision == 1 || (r.DoDate >= from && r.DoDate < until))) || r.DoneDate >= from || r.CancelDate >= from)
                .Select(r => new Reserve("groomer", r.Id, r.ReserveCode, r.BookerId, r.Groomer.OwnerId, r.AssigneeUserId,
                    r.Groomer.Name, r.UserPet.Name, r.DoDate, r.EndDate, r.CreateDate, r.PaidDate, r.DoneDate,
                    r.CancelDate, r.OwnerApprovalDeadline, r.IsReserved, r.IsCancel, r.CancelledByBooker,
                    r.OwnerDecision, r.Status, false, r.FinalAmount ?? r.Price,
                    _context.GroomerComments.Any(c => c.GroomerReserveId == r.Id && c.UserId == r.BookerId), r.LastRescheduleDate)).ToListAsync(ct));

            foreach (var r in rows)
            {
                var key = $"{r.Kind}:{r.Id}";
                var workflowOwns = await Application.Services.ReservationAutomationSrv.ReservationAutomationGuard.OwnsAsync(_context, r.Kind, r.Id, ct);
                var revision = (r.Rescheduled ?? r.Start).Ticks;
                var paidActive = r.IsReserved && !r.IsCancel && r.Status == 1;
                var courseInProgress = r.Kind == "coach" && await _context.CoachReserves.AnyAsync(x => x.Id == r.Id && x.SessionCount > 1 &&
                    _context.CoachTrainingSessions.Count(s => s.CoachReserveId == x.Id && !s.Cancelled && s.CompletedAtUtc != null) < x.SessionCount, ct);
                Func<Task<bool>> active = () => ReserveActiveAsync(r, ct);
                if (paidActive && r.Decision == 2)
                {
                    var tehran = MarketingQuietHours.TehranNow();
                    if (!workflowOwns && r.Start.Date == tehran.Date.AddDays(1) && tehran.Hour >= 18)
                        Add("PushAutomationRES4DayBefore", r.UserId, $"{key}:tomorrow:{revision}", "/reserve", valid: active,
                            tokens: new[] { r.Pet, r.Venue, r.Start.ToString("HH:mm") });
                    if (!workflowOwns && !r.Online && MessageAutomationRules.InWindow(now, r.Start.AddHours(-2), TimeSpan.FromHours(2)))
                        Add("PushAutomationRES4", r.UserId, $"{key}:before:{revision}", "/reserve", valid: active, tokens: new[] { r.Pet, r.Venue, r.Start.ToString("HH:mm") });
                    if (r.Online)
                    {
                        if (MessageAutomationRules.InWindow(now, r.Start.AddMinutes(-10), TimeSpan.FromMinutes(10)))
                            Add("PushAutomationAFT4", r.UserId, $"{key}:online-before:{revision}", "/reserve", priority: 0, valid: active, tokens: new[] { r.Pet, r.Venue });
                        if (MessageAutomationRules.InWindow(now, r.Start, TimeSpan.FromMinutes(10)))
                        {
                            var beforeKey = MessageAutomationRules.EventPath("/reserve", $"{key}:online-before:{revision}");
                            if (!await _context.PushNotifications.AnyAsync(n => n.UserId == r.UserId && n.Token5 == beforeKey, ct))
                                Add("PushAutomationAFT4AtTime", r.UserId, $"{key}:online-start:{revision}", "/reserve", priority: 0, valid: active, tokens: new[] { r.Pet, r.Venue });
                        }
                    }
                    if (!workflowOwns && !courseInProgress && MessageAutomationRules.InWindow(now, r.End.AddHours(2), TimeSpan.FromDays(1)))
                        foreach (var provider in new[] { r.OwnerId, r.Assignee ?? r.OwnerId }.Distinct())
                            Add("PushAutomationPRV4", provider, key + ":complete-reminder", "/operator", valid: active, tokens: new[] { r.Pet, r.Start.ToString("HH:mm") });
                }
                if (paidActive && r.Decision == 1 && r.Deadline > now)
                {
                    var paidAt = r.Paid ?? r.Created;
                    Func<Task<bool>> pending = () => ReservePendingAsync(r, ct);
                    if (!workflowOwns && now >= r.Deadline.Value.AddHours(-2))
                        Add("PushAutomationPRV1", r.OwnerId, key + ":decision-last", "/operator", priority: 1, valid: pending,
                            tokens: new[] { r.Pet, r.Start.ToJalaliDateTime(), r.Deadline.Value.ToString("HH:mm") });
                    else if (!workflowOwns && now >= paidAt.AddHours(3))
                        Add("PushAutomationPRV1", r.OwnerId, key + ":decision-first", "/operator", priority: 1, valid: pending,
                            tokens: new[] { r.Pet, r.Start.ToJalaliDateTime(), r.Deadline.Value.ToString("HH:mm") });
                    if (!workflowOwns && now >= r.Deadline.Value.AddHours(-1))
                        await EscalateAsync(key + ":decision-admin", r.Venue, r.ReserveCode, "کمتر از یک ساعت تا لغو خودکار رزرو بی‌پاسخ", ct);
                    if (now >= paidAt.AddHours(6))
                        Add("PushAutomationAFT3", r.UserId, key + ":waiting", "/reserve", valid: pending,
                            tokens: new[] { r.Venue, r.Deadline.Value.ToString("HH:mm") });
                }
                if (!workflowOwns && paidActive && r.Decision == 2 && !courseInProgress && now >= r.End.AddDays(3))
                    await EscalateAsync(key + ":completion-admin", r.Venue, r.ReserveCode, "وضعیت نهایی خدمت پس از سه روز ثبت نشده است", ct);
                if (r.Done is { } done && !r.IsCancel && r.Status == 2)
                {
                    if (r.Kind != "coach" && MessageAutomationRules.InWindow(now, done, TimeSpan.FromDays(1)))
                        Add("PushAutomationAFT1", r.UserId, key + ":completed", "/reserve",
                            tokens: new[] { r.Pet, r.Venue, MessageAutomationRules.Amount(r.FinalAmount) });
                    if (!r.Reviewed && MessageAutomationRules.InWindow(now, done.AddHours(3), TimeSpan.FromDays(4)))
                    {
                        var number = r.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        var hasCompletionInvite = await _context.PushNotifications.AnyAsync(n => n.UserId == r.UserId &&
                            n.PushPattern.PushType.Label == CustomerBookingReviews.PushLabel &&
                            n.Token4 == r.Kind && n.Token3 == number, ct);
                        if (!hasCompletionInvite)
                            Add(CustomerBookingReviews.LegacyMarketingLabel, r.UserId, key + ":review-first", "/reserve",
                                marketing: true, tokens: new[] { r.Pet, r.Venue });
                    }
                }
                if (r.IsCancel && r.CancelledByUser && r.Cancelled >= from)
                {
                    var refund = await _context.Wallets.AsNoTracking().Where(w => !w.Deleted && !w.Painding && w.IsIncrease && w.UserId == r.UserId &&
                        ((r.Kind == "clinic" && w.ClinicReserveId == r.Id) || (r.Kind == "coach" && w.CoachReserveId == r.Id) ||
                         (r.Kind == "groomer" && w.GroomerReserveId == r.Id))).SumAsync(w => (double?)w.Amount, ct) ?? 0;
                    if (refund > 0) Add("PushAutomationAFT2", r.UserId, key + ":cancelled", "/reserve", tokens: new[] { r.Venue, MessageAutomationRules.Amount(refund) });
                }
                if (r.IsCancel && r.Decision is 3 or 4 && r.Cancelled.HasValue && MessageAutomationRules.InWindow(now, r.Cancelled.Value.AddHours(1), TimeSpan.FromDays(1)) &&
                    !await HasReservationSinceAsync(r.UserId, r.Kind, r.Cancelled.Value, ct))
                    Add("PushAutomationRES5", r.UserId, key + ":alternatives", "/" + r.Kind, marketing: true, priority: 30,
                        valid: async () => !await HasReservationSinceAsync(r.UserId, r.Kind, r.Cancelled.Value, ct));
            }
            var today = MarketingQuietHours.TehranNow();
            if (today.Hour >= 8 && today.Hour < 12)
            {
                var agenda = rows.Where(r => r.IsReserved && !r.IsCancel && r.Status == 1 && r.Decision == 2 && r.Start.Date == today.Date)
                    .SelectMany(r => new[] { r.OwnerId, r.Assignee ?? r.OwnerId }.Distinct().Select(u => new { UserId = u, Reserve = r }));
                foreach (var group in agenda.GroupBy(x => x.UserId))
                {
                    var first = group.OrderBy(x => x.Reserve.Start).First().Reserve;
                    Add("PushAutomationPRV3", group.Key, "agenda:" + MessageAutomationRules.DateKey(today), "/operator",
                        tokens: new[] { group.Count().ToString(), first.Start.ToString("HH:mm"), first.Pet });
                }
            }
            await CollectPansionAsync(now, ct);
        }

        private Task<bool> ReserveActiveAsync(Reserve r, CancellationToken ct) => r.Kind switch
        {
            "clinic" => _context.ClinicReserves.AsNoTracking().AnyAsync(x => x.Id == r.Id && x.Status == 1 && x.IsReserved && !x.IsCancel && x.OwnerDecision == r.Decision && x.DoDate == r.Start, ct),
            "coach" => _context.CoachReserves.AsNoTracking().AnyAsync(x => x.Id == r.Id && x.Status == 1 && x.IsReserved && !x.IsCancel && x.OwnerDecision == r.Decision && x.DoDate == r.Start, ct),
            _ => _context.GroomerReserves.AsNoTracking().AnyAsync(x => x.Id == r.Id && x.Status == 1 && x.IsReserved && !x.IsCancel && x.OwnerDecision == r.Decision && x.DoDate == r.Start, ct)
        };
        private Task<bool> ReservePendingAsync(Reserve r, CancellationToken ct) => ReserveActiveAsync(r, ct);

        private async Task CollectPansionAsync(DateTime now, CancellationToken ct)
        {
            var until = now.AddDays(2);
            var from = now.AddDays(-1);
            var rows = await _context.PansionReserves.AsNoTracking()
                .Where(r => r.IsReserved && !r.IsCancel && r.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Paid &&
                    (r.OwnerDecision == 1 || (r.FromDate >= from && r.FromDate < until) || (r.ToDate >= from && r.ToDate < until)))
                .Select(r => new { r.Id, r.ReserveCode, r.BookerId, r.UserPet.Name, Venue = r.Pansion.Name, r.FromDate, r.ToDate, r.CreateDate,
                    r.OwnerDecision, r.OwnerApprovalDeadline, OwnerId = r.Pansion.Provider.UserId }).ToListAsync(ct);
            foreach (var r in rows)
            {
                var key = "pansion:" + r.Id;
                var workflowOwns = await Application.Services.ReservationAutomationSrv.ReservationAutomationGuard.OwnsAsync(_context, "pansion", r.Id, ct);
                Func<Task<bool>> valid = () => _context.PansionReserves.AnyAsync(x => x.Id == r.Id && x.IsReserved && !x.IsCancel && x.OwnerDecision == r.OwnerDecision && x.FromDate == r.FromDate && x.ToDate == r.ToDate, ct);
                if (!workflowOwns && r.OwnerDecision == 1 && r.OwnerApprovalDeadline > now)
                {
                    var firstDue = r.OwnerApprovalDeadline.Value.AddHours(-9);
                    if (now >= r.OwnerApprovalDeadline.Value.AddHours(-2))
                        Add("PushAutomationPRV1", r.OwnerId, key + ":decision-last", "/operator", priority: 1, valid: valid,
                            tokens: new[] { r.Name, r.FromDate?.ToJalaliDate() ?? "اقامت", r.OwnerApprovalDeadline.Value.ToString("HH:mm") });
                    else if (now >= firstDue)
                        Add("PushAutomationPRV1", r.OwnerId, key + ":decision-first", "/operator", priority: 1, valid: valid,
                            tokens: new[] { r.Name, r.FromDate?.ToJalaliDate() ?? "اقامت", r.OwnerApprovalDeadline.Value.ToString("HH:mm") });
                    if (now >= r.OwnerApprovalDeadline.Value.AddHours(-1))
                        await EscalateAsync(key + ":decision-admin", r.Venue, r.ReserveCode, "کمتر از یک ساعت تا لغو خودکار رزرو پانسیون", ct);
                }
                if (r.OwnerDecision != 2) continue;
                var tehran = MarketingQuietHours.TehranNow();
                if (!workflowOwns && r.FromDate?.Date == tehran.Date.AddDays(1) && tehran.Hour >= 18)
                    Add("PushAutomationPansionArrivalReminder", r.BookerId, key + ":arrival:" + r.FromDate.Value.Ticks, "/reserve", valid: valid,
                        tokens: new[] { r.Name, r.Venue });
                if (r.ToDate?.Date == tehran.Date.AddDays(1) && tehran.Hour >= 18)
                    Add("PushAutomationAFT9", r.BookerId, key + ":departure:" + r.ToDate.Value.Ticks, "/reserve", valid: valid,
                        tokens: new[] { r.Name, r.Venue });
            }
            var agendaTime = MarketingQuietHours.TehranNow();
            if (agendaTime.Hour >= 8 && agendaTime.Hour < 12)
                foreach (var group in rows.Where(r => r.OwnerDecision == 2 && (r.FromDate?.Date == agendaTime.Date || r.ToDate?.Date == agendaTime.Date)).GroupBy(r => new { r.OwnerId, r.Venue }))
                    Add("PushAutomationPRV3Variant2", group.Key.OwnerId, "pansion-agenda:" + group.Key.Venue + ":" + MessageAutomationRules.DateKey(agendaTime), "/operator",
                        tokens: new[] { group.Count(r => r.FromDate?.Date == agendaTime.Date).ToString(), group.Count(r => r.ToDate?.Date == agendaTime.Date).ToString(), group.Key.Venue });
        }
    }
}
