using Application.Common.Enumerable;
using Application.Common.Security;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationAutomationSrv
{
    public sealed record ReservationAutomationActionResult(int Status, object Value);
    public sealed class ReservationAutomationActionInput
    {
        public string Action { get; set; }
    }
    public sealed class ReservationAutomationSettingsInput
    {
        public bool Enabled { get; set; }
        public long? PrimaryAdminId { get; set; }
        public long? BackupAdminId { get; set; }
    }
    public sealed class ReservationAutomationRuleInput
    {
        public int InitialMinutes { get; set; }
        public int ReminderMinutes { get; set; }
        public int AdminMinutes { get; set; }
        public int BackupMinutes { get; set; }
        public bool Enabled { get; set; }
    }

    /// <summary>Records authenticated workflow facts; never changes bookings or financial state.</summary>
    public sealed class ReservationAutomationActions
    {
        private readonly IDataBaseContext _db;
        private readonly ReservationAutomationSource _source;
        public ReservationAutomationActions(IDataBaseContext db, ReservationAutomationSource source)
        { _db = db; _source = source; }

        private static ReservationAutomationActionResult Error(int status, string message) => new(status, new { message });

        private async Task<bool> IsProviderActorAsync(ReservationAutomationSnapshot source, long actorId, CancellationToken ct)
        {
            if (source.ProviderId == actorId) return true;
            return source.Kind switch
            {
                "clinic" => await _db.ClinicReserves.AsNoTracking().AnyAsync(r => r.Id == source.ReserveId && r.AssigneeUserId == actorId, ct),
                "coach" => await _db.CoachReserves.AsNoTracking().AnyAsync(r => r.Id == source.ReserveId && r.AssigneeUserId == actorId, ct),
                "groomer" => await _db.GroomerReserves.AsNoTracking().AnyAsync(r => r.Id == source.ReserveId && r.AssigneeUserId == actorId, ct),
                _ => false
            };
        }

        public async Task<ReservationAutomationActionResult> ActAsync(string kind, long id, string action, long actorId, CancellationToken ct)
        {
            if (kind is not ("clinic" or "coach" or "groomer" or "pansion" or "trip") || id <= 0)
                return Error(404, "رزرو یافت نشد.");
            if (action is not ("readiness" or "start" or "arrived" or "contact_attempt" or "customer_complete" or "handover" or "dispute" or "no_show" or "customer_present"))
                return Error(400, "عملیات نامعتبر است.");
            await using var tx = await _db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await _db.AcquireTransactionLockAsync($"reservation-automation:{kind}:{id}", cancellationToken: ct);
            var source = await _source.FindAsync(kind, id, ct);
            if (source == null) return Error(404, "رزرو یافت نشد.");
            var allowed = action is "customer_complete" or "dispute" or "customer_present" ? source.CustomerId == actorId : await IsProviderActorAsync(source, actorId, ct);
            // Missing and unrelated bookings have the same response and never reveal booking details.
            if (!allowed) return Error(404, "رزرو یافت نشد.");
            if (source.IsCancelled && action is not ("dispute" or "resolve_dispute")) return Error(409, "رزرو لغو شده است.");
            var fact = await _db.ReservationAutomationFacts.AsTracking().FirstOrDefaultAsync(f => f.Kind == kind && f.ReserveId == id && f.Revision == source.Revision, ct);
            var active = source.IsPaid && (source.Decision == 0 || source.Decision == 2) && !source.DoneAt.HasValue;
            if (action is "readiness" or "start" or "arrived" or "contact_attempt" or "no_show" or "customer_present")
            {
                if (!active) return Error(409, "رزرو باید پرداخت و تأیید شده و فعال باشد.");
            }
            if (action == "handover" && kind != "pansion") return Error(400, "تحویل فقط برای پانسیون مجاز است.");
            if (action == "handover" && (!source.IsPaid || source.Decision is not (0 or 2)))
                return Error(409, "رزرو باید پرداخت و تأیید شده باشد.");
            if (action == "customer_complete" && (!source.IsPaid || !source.DoneAt.HasValue))
                return Error(409, "ارائه‌دهنده هنوز پایان خدمت را ثبت نکرده است.");
            var openDispute = await _db.ReservationAutomationFacts.AnyAsync(f => f.Kind == kind && f.ReserveId == id && f.DisputedAt != null && f.ResolvedAt == null, ct);
            if (action == "customer_complete" && openDispute)
                return Error(409, "ابتدا باید اختلاف باز بررسی و حل شود.");
            if (action == "dispute" && openDispute) return Error(409, "برای این رزرو اختلاف باز ثبت شده است.");
            if (action == "dispute" && !source.IsPaid) return Error(409, "رزرو پرداخت نشده است.");
            if (action == "no_show" && (fact?.ProviderArrivedAt == null || fact.ContactAttemptAt == null))
                return Error(409, "ابتدا حضور و تلاش برای تماس را ثبت کنید.");
            if (action == "resolve_dispute" && fact?.DisputedAt == null)
                return Error(409, "اختلاف بازی وجود ندارد.");
            var now = DateTime.Now;
            if (fact == null)
            {
                fact = new ReservationAutomationFact { Kind = kind, ReserveId = id, Revision = source.Revision };
                _db.ReservationAutomationFacts.Add(fact);
            }
            switch (action)
            {
                case "readiness": fact.ReadyAt ??= now; break;
                case "start": fact.StartedAt ??= now; break;
                case "arrived": fact.ProviderArrivedAt ??= now; break;
                case "contact_attempt": fact.ContactAttemptAt ??= now; break;
                case "customer_complete": fact.CustomerCompletedAt ??= now; break;
                case "handover": fact.HandoverAt ??= now; break;
                case "dispute": fact.DisputedAt ??= now; break;
                case "resolve_dispute": fact.ResolvedAt ??= now; break;
                case "no_show": fact.NoShowReportedAt ??= now; break;
                case "customer_present": fact.NoShowReportedAt = null; break;
            }
            fact.UpdatedAt = now;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(200, fact);
        }

        public async Task<ReservationAutomationActionResult> StateAsync(string kind, long id, long actorId, CancellationToken ct)
        {
            var source = id > 0 ? await _source.FindAsync(kind, id, ct) : null;
            if (source == null) return Error(404, "رزرو یافت نشد.");
            var isCustomer = source.CustomerId == actorId;
            var isProvider = await IsProviderActorAsync(source, actorId, ct);
            if (!isCustomer && !isProvider) return Error(404, "رزرو یافت نشد.");
            var fact = await ReservationAutomationEligibility.ReadFactAsync(_db, source, ct);
            return new(200, new
            {
                isCustomer, isProvider, source.IsPaid, source.IsCancelled, source.Decision, source.DoneAt, source.StartAt, source.EndAt,
                requiresProviderReadiness = ReservationAutomationEligibility.RequiresProviderReadiness(source.Kind),
                source.Revision, source.NativeStartedAt, source.NativeHandoverAt, source.FinalAmount, fact
            });
        }

        public async Task<ReservationAutomationActionResult> SettingsAsync(ReservationAutomationSettingsInput input, CancellationToken ct)
        {
            if (input == null) return Error(400, "تنظیمات لازم است.");
            if (input.PrimaryAdminId.HasValue && input.PrimaryAdminId == input.BackupAdminId)
                return Error(400, "مدیر اصلی و پشتیبان باید متفاوت باشند.");
            if (input.Enabled && (!input.PrimaryAdminId.HasValue || !input.BackupAdminId.HasValue))
                return Error(400, "مدیر اصلی و پشتیبان را انتخاب کنید.");
            await using var tx = await _db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await _db.AcquireTransactionLockAsync("reservation-automation:settings", cancellationToken: ct);
            foreach (var adminId in new[] { input.PrimaryAdminId, input.BackupAdminId }.Where(x => x.HasValue).Select(x => x.Value))
            {
                var admin = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == adminId && !u.Deleted && !u.Locked && u.RoleId == (long)RoleEnum.Admin, ct);
                var mobile = SuperAdminIdentity.NormalizeMobile(admin?.Mobile);
                if (admin == null || mobile.Length != 11 || !mobile.StartsWith("09") || !mobile.All(char.IsDigit))
                    return Error(400, "مدیر انتخاب‌شده باید فعال و دارای شماره موبایل معتبر باشد.");
            }
            var settings = await _db.ReservationAutomationSettings.AsTracking().OrderBy(s => s.Id).FirstOrDefaultAsync(ct);
            if (settings == null)
            {
                settings = new ReservationAutomationSetting();
                _db.ReservationAutomationSettings.Add(settings);
            }
            settings.Enabled = input.Enabled;
            settings.PrimaryAdminId = input.PrimaryAdminId;
            settings.BackupAdminId = input.BackupAdminId;
            if (input.Enabled && settings.ActivatedAt == default) settings.ActivatedAt = DateTime.Now;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(200, settings);
        }

        public async Task<ReservationAutomationActionResult> RuleAsync(long id, ReservationAutomationRuleInput input, CancellationToken ct)
        {
            if (input == null || input.InitialMinutes < 0 || input.InitialMinutes >= input.ReminderMinutes ||
                input.ReminderMinutes >= input.AdminMinutes || input.AdminMinutes >= input.BackupMinutes || input.BackupMinutes > 10080)
                return Error(400, "زمان‌ها باید به‌ترتیب افزایشی بین صفر و ۱۰۰۸۰ دقیقه باشند.");
            await using var tx = await _db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await _db.AcquireTransactionLockAsync($"reservation-automation:rule:{id}", cancellationToken: ct);
            var rule = await _db.ReservationAutomationRules.AsTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
            if (rule == null) return Error(404, "قانون یافت نشد.");
            rule.InitialMinutes = input.InitialMinutes;
            rule.ReminderMinutes = input.ReminderMinutes;
            rule.AdminMinutes = input.AdminMinutes;
            rule.BackupMinutes = input.BackupMinutes;
            rule.Enabled = input.Enabled;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(200, rule);
        }

        public async Task<ReservationAutomationActionResult> CaseAsync(long id, long actorId, bool superAdmin, bool resolve, CancellationToken ct)
        {
            var identity = await _db.ReservationAutomationCases.AsNoTracking().Where(c => c.Id == id)
                .Select(c => new { c.Kind, c.ReserveId }).FirstOrDefaultAsync(ct);
            if (identity == null) return Error(404, "پرونده یافت نشد.");
            await using var tx = await _db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await _db.AcquireTransactionLockAsync($"reservation-automation:{identity.Kind}:{identity.ReserveId}", cancellationToken: ct);
            var item = await _db.ReservationAutomationCases.AsTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
            if (item != null) await _db.Entry(item).ReloadAsync(ct);
            if (item == null || (!superAdmin && item.PrimaryAdminId != actorId && item.BackupAdminId != actorId))
                return Error(404, "پرونده یافت نشد.");
            if (resolve)
            {
                if (item.Scenario == "dispute")
                {
                    var fact = await _db.ReservationAutomationFacts.AsTracking().FirstOrDefaultAsync(f =>
                        f.Kind == item.Kind && f.ReserveId == item.ReserveId && f.DisputedAt == item.AnchorAt, ct);
                    if (fact?.DisputedAt != null)
                    {
                        fact.ResolvedAt ??= DateTime.Now;
                        fact.UpdatedAt = DateTime.Now;
                    }
                }
                item.ClosedAt ??= DateTime.Now;
            }
            else item.AcknowledgedAt ??= DateTime.Now;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new(200, item);
        }
    }
}
