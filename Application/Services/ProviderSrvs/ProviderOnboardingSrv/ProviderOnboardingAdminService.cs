using Application.Common.Enumerable.Message;
using Application.Common.Interface;
using Application.Common.Security;
using Application.Services.ProviderSrvs.ProviderOnboardingSrv.Dto;
using Application.Services.ProviderSrvs.ProviderOnboardingSrv.Iface;
using Application.Services.Setting.MessageSenderSrv.Iface;
using Entities.Entities.ProviderField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Data;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Application.Services.ProviderSrvs.ProviderOnboardingSrv;

public sealed class ProviderOnboardingAdminService(IDataBaseContext _db, IMessageSenderService _messageSender,
    ILoggerFactory loggerFactory) : IProviderOnboardingAdminService
{
    private readonly ILogger _logger = loggerFactory.CreateLogger("Api.Areas.Admin.Controllers.ProviderOnboardingController");

    public async Task<object> ListAsync(string kind, string status, bool countsOnly)
    {
        if (countsOnly)
        {
            var counts = await _db.ProviderOnboardingApplications.AsNoTracking()
                .Where(x => x.Status == "PendingReview" && (x.Kind == "Provider" || x.Kind == "Agency"))
                .GroupBy(x => x.Kind).Select(g => new { Kind = g.Key, Count = g.LongCount() }).ToListAsync();
            var providerPendingCount = counts.Where(x => x.Kind == "Provider").Sum(x => x.Count);
            var agencyPendingCount = counts.Where(x => x.Kind == "Agency").Sum(x => x.Count);
            return new { isSuccess = true, data = new { providerPendingCount, agencyPendingCount,
                totalPendingCount = providerPendingCount + agencyPendingCount } };
        }
        var query = _db.ProviderOnboardingApplications.AsNoTracking().AsQueryable();
        if (kind == "Provider" || kind == "Agency") query = query.Where(x => x.Kind == kind);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.Status == status);
        var data = await query.OrderByDescending(x => x.SubmittedAt).ThenByDescending(x => x.Id).Take(200)
            .Select(x => new { x.Id, x.UserId, x.Kind, x.RoleLabel, x.Status, x.BusinessName,
                x.FirstName, x.LastName, x.City, x.SubmittedAt, x.ReviewerNote }).ToListAsync();
        return new { isSuccess = true, data };
    }

    public async Task<ProviderOnboardingResult> FindAsync(long id)
    {
        var x = await _db.ProviderOnboardingApplications.AsNoTracking().Include(a => a.Documents).Include(a => a.Events)
            .FirstOrDefaultAsync(a => a.Id == id);
        if (x == null) return new(ProviderOnboardingStatus.Missing);
        var applicant = await _db.Users.AsNoTracking().Where(u => u.Id == x.UserId)
            .Select(u => new { u.FirstName, u.LastName, u.Mobile }).FirstOrDefaultAsync();
        var userName = $"{applicant?.FirstName} {applicant?.LastName}".Trim();
        return new(ProviderOnboardingStatus.Success, new { isSuccess = true, data = new { x.Id, x.UserId, userName, userMobile = applicant?.Mobile, x.ProviderId, x.Kind, x.RoleLabel, x.Status,
            x.FirstName, x.LastName, x.NationalCode, x.BirthDate, x.ApplicantType, x.CompanyName,
            x.CompanyNationalId, x.CardNumber, x.Iban, x.City, x.BusinessName, x.BusinessAddress, x.BusinessPhone,
            x.DetailsJson, x.ReviewerNote, x.SubmittedAt, x.ReviewedAt,
            documents = x.Documents.Select(d => new { d.Id, d.Kind, d.FileName }),
            events = x.Events.OrderByDescending(e => e.CreatedAt).Select(e => new { e.Status, e.Note, e.ActorUserId, e.CreatedAt }) } });
    }

    public async Task<ProviderOnboardingResult> FindDocumentAsync(long documentId)
    {
        var document = await _db.ProviderOnboardingDocuments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == documentId);
        if (document == null) return new(ProviderOnboardingStatus.Missing);
        if (!SensitiveDataProtector.IsConfigured) return new(ProviderOnboardingStatus.Unavailable);
        var content = Convert.FromBase64String(SensitiveDataProtector.Unprotect(document.ProtectedContent));
        return new(ProviderOnboardingStatus.Success, new ProviderOnboardingDocumentContent(content, document.ContentType));
    }

    public async Task<ProviderOnboardingResult> DecideAsync(long adminId, long id, OnboardingDecision input)
    {
        if (input == null || !new[] { "Approved", "NeedsEdit", "Rejected" }.Contains(input.Status)) return new(ProviderOnboardingStatus.Invalid);
        if (input.Status != "Approved" && string.IsNullOrWhiteSpace(input.Note))
            return new(ProviderOnboardingStatus.Invalid, new { isSuccess = false, message = "دلیل اصلاح یا رد را وارد کنید." });
        await using var tx = await _db.BeginTransactionAsync(IsolationLevel.Serializable);
        var item = await _db.ProviderOnboardingApplications.AsTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (item == null) return new(ProviderOnboardingStatus.Missing);
        if (item.Status != "PendingReview") return new(ProviderOnboardingStatus.Conflict, new { isSuccess = false, message = "درخواست در انتظار بررسی نیست." });
        if (input.Status == "Approved" && item.Kind == "Provider")
        {
            var user = await _db.Users.AsTracking().FirstOrDefaultAsync(x => x.Id == item.UserId && !x.Deleted);
            if (user == null)
                return new(ProviderOnboardingStatus.Conflict, new { isSuccess = false, message = "حساب کاربری متقاضی حذف شده یا وجود ندارد." });

            var provider = await _db.Providers.AsTracking().FirstOrDefaultAsync(x => x.UserId == item.UserId && !x.Deleted);
            if (provider == null)
            {
                provider = new global::Entities.Entities.ProviderField.Provider { UserId = item.UserId, Active = true, Approved = true, CreateDate = DateTime.UtcNow };
                _db.Providers.Add(provider);
            }
            else { provider.Active = true; provider.Approved = true; }
            user.IsProvider = true;
            user.FirstName = item.FirstName;
            user.LastName = item.LastName;
            await _db.SaveChangesAsync();
            item.ProviderId = provider.Id;
            using var details = JsonDocument.Parse(item.DetailsJson ?? "{}");
            if (details.RootElement.ValueKind == JsonValueKind.Object
                && details.RootElement.TryGetProperty("serviceRoles", out var services)
                && services.ValueKind == JsonValueKind.Array)
            {
                var labels = services.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
                    .Select(x => x.GetString()).Distinct().ToArray();
                var allowed = new[] { "Store", "Clinic", "Groomer", "Coach", "School", "Pansion" };
                if (labels.Length == 0 || labels.Any(x => !allowed.Contains(x)))
                    return new(ProviderOnboardingStatus.Conflict, new { isSuccess = false, message = "خدمات درخواست معتبر نیست." });
                var roles = await _db.ProviderRoles.AsNoTracking()
                    .Where(x => labels.Contains(x.Label) && x.Active && !x.Deleted).ToListAsync();
                if (roles.Count != labels.Length)
                    return new(ProviderOnboardingStatus.Conflict, new { isSuccess = false, message = "یکی از نقش‌های فعالیت فعال نیست." });
                foreach (var role in roles)
                {
                    var assignment = await _db.ProviderRoleAssignments.AsTracking()
                        .FirstOrDefaultAsync(x => x.ProviderId == provider.Id && x.ProviderRoleId == role.Id && !x.Deleted);
                    if (assignment == null) _db.ProviderRoleAssignments.Add(new ProviderRoleAssignment
                        { ProviderId = provider.Id, ProviderRoleId = role.Id, Approved = true });
                    else assignment.Approved = true;
                }
            }
        }
        if (input.Status == "Approved" && item.Kind == "Agency")
        {
            var provider = await _db.Providers.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == item.UserId && x.Active && x.Approved && !x.Deleted);
            if (provider == null) return new(ProviderOnboardingStatus.Conflict, new { isSuccess = false, message = "ارائه‌دهنده هنوز تأیید نشده است." });
            var role = await _db.ProviderRoles.AsNoTracking().FirstOrDefaultAsync(x => x.Label == item.RoleLabel && x.Active && !x.Deleted);
            if (role == null) return new(ProviderOnboardingStatus.Conflict, new { isSuccess = false, message = "نقش فعالیت فعال نیست." });
            var assignment = await _db.ProviderRoleAssignments.AsTracking().FirstOrDefaultAsync(x => x.ProviderId == provider.Id && x.ProviderRoleId == role.Id && !x.Deleted);
            if (assignment == null) _db.ProviderRoleAssignments.Add(new ProviderRoleAssignment { ProviderId = provider.Id, ProviderRoleId = role.Id, Approved = true });
            else assignment.Approved = true;
            item.ProviderId = provider.Id;
        }
        item.Status = input.Status;
        item.ReviewerNote = input.Note?.Trim();
        item.ReviewedByUserId = adminId;
        item.ReviewedAt = DateTime.UtcNow;
        item.UpdatedAt = DateTime.UtcNow;
        _db.ProviderOnboardingEvents.Add(new ProviderOnboardingEvent { ApplicationId = item.Id,
            ActorUserId = adminId, Status = input.Status,
            Note = item.ReviewerNote, CreatedAt = DateTime.UtcNow });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        if (input.Status == "Approved" && item.Kind == "Provider") await SendApprovedSmsAsync(item.UserId);
        return new(ProviderOnboardingStatus.Success, new { isSuccess = true });
    }

    private async Task SendApprovedSmsAsync(long userId)
    {
        try
        {
            var user = await _db.Users.AsNoTracking().Where(x => x.Id == userId)
                .Select(x => new { x.Mobile, x.FirstName }).FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(user?.Mobile))
            {
                _logger.LogWarning("Provider onboarding approval SMS skipped: no mobile for user {UserId}.", userId);
                return;
            }
            var name = string.IsNullOrWhiteSpace(user.FirstName) ? "ارائه‌دهنده" : user.FirstName.Trim();
            await _messageSender.SendMessageAsync(MessageTypeEnum.ProviderOnboardingApprovedForUser, user.Mobile, null, token1: name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Provider onboarding approval SMS failed for user {UserId}.", userId);
        }
    }
}
