using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using Entities.Entities;
using Entities.Entities.ProviderField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Setting.NoticeSrv
{
    /// <summary>
    /// Saved PendingReview events are the outbox; a persisted Notice acknowledges each submission.
    /// Call only after the submission transaction has committed. Failures never fail submission.
    /// </summary>
    public sealed class ProviderOnboardingAdminNotice
    {
        private const string ProviderLabel = "ProviderOnboarding.ProviderSubmitted";
        private const string AgencyLabel = "ProviderOnboarding.AgencySubmitted";
        private const string SubmissionPrefix = "ProviderOnboarding.Submitted:";
        private readonly IDataBaseContext _context;
        private readonly INoticeEventService _notices;
        private readonly ILogger<ProviderOnboardingAdminNotice> _logger;

        public ProviderOnboardingAdminNotice(IDataBaseContext context, INoticeEventService notices,
            ILogger<ProviderOnboardingAdminNotice> logger)
        { _context = context; _notices = notices; _logger = logger; }

        public Task TryNotifyAsync(long eventId) => TryNotifyCoreAsync(eventId, CancellationToken.None);

        public async Task RunAsync(CancellationToken ct = default)
        {
            if (HasAmbientTransaction())
            {
                _logger.LogWarning("Onboarding notice retry deferred until the current transaction ends.");
                return;
            }
            try
            {
                // Existing indexes: applications (Kind,Status,SubmittedAt), events (ApplicationId,CreatedAt),
                // and the unique Notice.DeduplicationKey. Only 100 event ids enter application memory.
                var ids = await PendingSubmissions(_context.ProviderOnboardingEvents.AsNoTracking(),
                        _context.Notices.AsNoTracking())
                    .OrderBy(x => x.Id).Select(x => x.Id).Take(100).ToListAsync(ct);
                foreach (var id in ids)
                {
                    ct.ThrowIfCancellationRequested();
                    await TryNotifyCoreAsync(id, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Onboarding notice scan failed; saved submissions remain available for retry.");
            }
        }

        private async Task TryNotifyCoreAsync(long eventId, CancellationToken ct)
        {
            if (eventId <= 0) return;
            NoticeCreateDto notice = null;
            try
            {
                // NoticeEventService dispatches immediately after SaveChanges: never enlist it in an
                // uncommitted caller transaction or the short transaction that seeds its notice types.
                if (HasAmbientTransaction())
                {
                    _logger.LogWarning("Onboarding notice for event {EventId} deferred until transaction commit.", eventId);
                    return;
                }
                await EnsureNoticeTypesAsync(ct);
                // Recheck the event/application immediately before delivery; skip old, reviewed, or
                // already notified submissions. Project only fields safe for the admin notification.
                var submission = await PendingSubmissions(_context.ProviderOnboardingEvents.AsNoTracking(),
                        _context.Notices.AsNoTracking())
                    .Where(x => x.Id == eventId)
                    .Select(x => new ProviderOnboardingEvent
                    {
                        Id = x.Id, ApplicationId = x.ApplicationId, ActorUserId = x.ActorUserId, Status = x.Status,
                        Application = new ProviderOnboardingApplication
                        {
                            Id = x.ApplicationId, Kind = x.Application.Kind, Status = x.Application.Status,
                            FirstName = x.Application.FirstName, LastName = x.Application.LastName,
                            BusinessName = x.Application.BusinessName, CompanyName = x.Application.CompanyName,
                            RoleLabel = x.Application.RoleLabel
                        }
                    }).FirstOrDefaultAsync(ct);
                if (submission == null) return;
                ct.ThrowIfCancellationRequested();
                notice = BuildSubmissionNotice(submission);
                if (notice == null) return;
                var result = await _notices.CreateAsync(notice);
                if (result?.IsSuccess != true || result.Data == null)
                    _logger.LogWarning("Onboarding notice for event {EventId} was not created and remains pending for retry.", eventId);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                // NoticeEventService handles unique-key conflicts, but another failed SaveChanges
                // can leave its new Notice Added. Do not carry that failed insert into the next event.
                if (notice != null)
                    foreach (var pending in _context.Notices.Local.Where(x => x.DeduplicationKey == notice.DeduplicationKey
                        && _context.Entry(x).State == EntityState.Added).ToList())
                        _context.Entry(pending).State = EntityState.Detached;
                _logger.LogError(ex, "Onboarding notice for event {EventId} failed and will be retried.", eventId);
            }
        }

        public static IQueryable<ProviderOnboardingEvent> PendingSubmissions(
            IQueryable<ProviderOnboardingEvent> events, IQueryable<Notice> notices) => events
            .Where(x => x.Status == "PendingReview" && x.Application.Status == "PendingReview"
                && (x.Application.Kind == "Provider" || x.Application.Kind == "Agency")
                && !events.Any(newer => newer.ApplicationId == x.ApplicationId && newer.Id > x.Id)
                && !notices.Any(notice => notice.DeduplicationKey ==
                    SubmissionPrefix + x.ApplicationId.ToString() + ":" + x.Id.ToString()));

        public static NoticeCreateDto BuildSubmissionNotice(ProviderOnboardingEvent submission)
        {
            var application = submission?.Application;
            if (application == null || submission.Id <= 0 || application.Id != submission.ApplicationId
                || submission.Status != "PendingReview" || application.Status != "PendingReview"
                || (application.Kind != "Provider" && application.Kind != "Agency")) return null;
            return new NoticeCreateDto
            {
                Label = application.Kind == "Provider" ? ProviderLabel : AgencyLabel,
                ActorUserId = submission.ActorUserId,
                ReferenceType = "ProviderOnboarding", ReferenceId = application.Id,
                DeduplicationKey = SubmissionPrefix + application.Id.ToString(CultureInfo.InvariantCulture)
                    + ":" + submission.Id.ToString(CultureInfo.InvariantCulture),
                Metadata = new Dictionary<string, string>
                {
                    ["kind"] = application.Kind,
                    ["applicantName"] = string.Join(" ", new[] { application.FirstName, application.LastName }
                        .Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim())),
                    ["businessName"] = (string.IsNullOrWhiteSpace(application.BusinessName)
                        ? application.CompanyName : application.BusinessName)?.Trim() ?? string.Empty,
                    ["role"] = application.RoleLabel?.Trim() ?? string.Empty
                }
            };
        }

        public static NoticeType CreateNoticeType(string kind)
        {
            if (kind != "Provider" && kind != "Agency") throw new ArgumentOutOfRangeException(nameof(kind));
            return new NoticeType
            {
                Label = kind == "Provider" ? ProviderLabel : AgencyLabel,
                Title = kind == "Provider" ? "درخواست جدید ارائه‌دهندگی" : "درخواست جدید نمایندگی",
                Name = kind == "Provider"
                    ? "درخواست ثبت‌نام ارائه‌دهنده «{applicantName}» ارسال شد و منتظر بررسی است."
                    : "درخواست ثبت‌نام نمایندگی «{businessName}» ارسال شد و منتظر بررسی است.",
                Importance = NoticeImportance.Important, IsActive = true,
                NavigationTemplate = "/admin/provider/onboarding?kind=" + kind + "&applicationId={referenceId}"
            };
        }

        private bool HasAmbientTransaction() => _context.CurrentTransaction != null
            || System.Transactions.Transaction.Current != null;

        private async Task EnsureNoticeTypesAsync(CancellationToken ct)
        {
            var labels = new[] { ProviderLabel, AgencyLabel };
            if (await _context.NoticeTypes.AsNoTracking().CountAsync(x => labels.Contains(x.Label), ct) == 2) return;
            var added = new List<NoticeType>();
            try
            {
                await using var tx = await _context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
                await _context.AcquireTransactionLockAsync("notice-types:provider-onboarding", cancellationToken: ct);
                var existing = await _context.NoticeTypes.AsNoTracking().Where(x => labels.Contains(x.Label))
                    .Select(x => x.Label).ToListAsync(ct);
                foreach (var kind in new[] { "Provider", "Agency" })
                {
                    var definition = CreateNoticeType(kind);
                    if (existing.Contains(definition.Label)) continue;
                    _context.NoticeTypes.Add(definition);
                    added.Add(definition);
                }
                // Existing settings (including deliberate deactivation) are never reset.
                if (added.Count > 0) await _context.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            finally
            {
                // A failed insert/commit must not poison subsequent submission notifications in this scope.
                foreach (var definition in added) _context.Entry(definition).State = EntityState.Detached;
            }
            // The transaction has been disposed before this method returns to CreateAsync's caller.
        }
    }
}
