using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Services.CommonSrv.PushBroadcastSrv;
using Application.Services.MarketingSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Setting.SmsSrv;

public sealed record SaveSmsCampaignInput(string Title, string Body, long? PetTypeId, DateTime? SendDate,
    PushRecurrenceEnum RecurrenceType, int? Revision);

public sealed record SavedSmsCampaignView(Guid Id, string Title, string Body, long? PetTypeId, DateTime? SendDate,
    int RecurrenceType, bool ScheduleCompleted, DateTime? LastScheduledAt, int Revision);

public sealed partial class SmsCampaignService
{
    internal const string AutomaticBatchPrefix = "auto:";

    public async Task<BaseResultDto<SavedSmsCampaignView[]>> GetSavedAsync(long actor, CancellationToken ct)
    {
        if (!await IsAdminAsync(actor, ct)) return Fail<SavedSmsCampaignView[]>(Resource.Notification.AccessDenied);

        var campaigns = await db.SavedSmsCampaigns.AsNoTracking().OrderByDescending(item => item.UpdatedAtUtc).ToArrayAsync(ct);
        return new(true, campaigns.Select(ToView).ToArray());
    }

    public async Task<BaseResultDto<SavedSmsCampaignView>> GetSavedAsync(long actor, Guid id, CancellationToken ct)
    {
        if (!await IsAdminAsync(actor, ct)) return Fail<SavedSmsCampaignView>(Resource.Notification.AccessDenied);
        var campaign = await db.SavedSmsCampaigns.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        return campaign == null ? Fail<SavedSmsCampaignView>("کمپین پیامک پیدا نشد.") : new(true, ToView(campaign));
    }

    public async Task<BaseResultDto<SavedSmsCampaignView>> SaveAsync(long actor, Guid id, SaveSmsCampaignInput input, CancellationToken ct)
    {
        if (!await IsAdminAsync(actor, ct)) return Fail<SavedSmsCampaignView>(Resource.Notification.AccessDenied);
        if (input == null || id == Guid.Empty) return Fail<SavedSmsCampaignView>("کمپین معتبر نیست.");
        var title = input.Title?.Trim();
        var body = input.Body?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > 120)
            return Fail<SavedSmsCampaignView>("عنوان کمپین باید بین ۱ تا ۱۲۰ نویسه باشد.");
        if (string.IsNullOrEmpty(body) || body.Length > MaxBodyLength)
            return Fail<SavedSmsCampaignView>("متن پیامک باید بین ۱ تا ۱۸۰۰ نویسه باشد.");
        if (!Enum.IsDefined(input.RecurrenceType) || (input.SendDate == null && input.RecurrenceType != PushRecurrenceEnum.None)
            || (input.SendDate is DateTime date && date.Kind != DateTimeKind.Unspecified))
            return Fail<SavedSmsCampaignView>("زمان‌بندی را به وقت تهران وارد کنید.");
        if (!await IsPetTypeAvailableAsync(input.PetTypeId, ct))
            return Fail<SavedSmsCampaignView>("نوع پت معتبر نیست.");

        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await db.AcquireTransactionLockAsync(TemplateLock(id), cancellationToken: ct);
        var campaign = await db.SavedSmsCampaigns.AsTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        var sameSchedule = campaign != null && campaign.SendDate == input.SendDate && campaign.RecurrenceType == (int)input.RecurrenceType;
        if (campaign != null && sameSchedule && campaign.Title == title && campaign.Body == body && campaign.PetTypeId == input.PetTypeId)
            return new(true, ToView(campaign));
        if (campaign?.Revision != input.Revision)
            return Fail<SavedSmsCampaignView>("کمپین تغییر کرده است. فهرست را تازه کنید و دوباره ویرایش کنید.");

        var now = MarketingQuietHours.TehranNow();
        if (!sameSchedule && input.RecurrenceType == PushRecurrenceEnum.None && input.SendDate is DateTime sendDate && sendDate <= now)
            return Fail<SavedSmsCampaignView>("تاریخ ارسال یک‌باره باید در آینده باشد.");
        if (!sameSchedule && input.SendDate.HasValue && await GetConfiguredSenderAsync(ct) == null)
            return Fail<SavedSmsCampaignView>(MissingSender);

        if (campaign == null)
        {
            campaign = new SavedSmsCampaign { Id = id };
            db.SavedSmsCampaigns.Add(campaign);
        }
        if (!sameSchedule)
        {
            campaign.ScheduleCursor = now;
            campaign.LastScheduledAt = null;
        }
        campaign.Title = title;
        campaign.Body = body;
        campaign.PetTypeId = input.PetTypeId;
        campaign.SendDate = input.SendDate;
        campaign.RecurrenceType = (int)input.RecurrenceType;
        campaign.UpdatedAtUtc = DateTime.UtcNow;
        campaign.Revision++;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(true, ToView(campaign));
    }

    public async Task<BaseResultDto> DeleteAsync(long actor, Guid id, int revision, CancellationToken ct)
    {
        if (!await IsAdminAsync(actor, ct)) return new(false, Resource.Notification.AccessDenied);

        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await db.AcquireTransactionLockAsync(TemplateLock(id), cancellationToken: ct);
        var campaign = await db.SavedSmsCampaigns.AsTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (campaign == null) return new(true);
        if (campaign.Revision != revision) return new(false, "کمپین تغییر کرده است. فهرست را تازه کنید و دوباره تلاش کنید.");

        var batchPrefix = AutomaticBatchPrefix + id.ToString("N") + ":";
        await db.Smses.Where(sms => sms.SmsType.Label == Label && !sms.IsSend && sms.Status == null && sms.Token1.StartsWith(batchPrefix))
            .ExecuteUpdateAsync(set => set.SetProperty(sms => sms.Status, (bool?)false)
                .SetProperty(sms => sms.StatusText, "SMS_CAMPAIGN_DELETED"), ct);
        db.SavedSmsCampaigns.Remove(campaign);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(true);
    }

    public async Task DispatchDueAsync(CancellationToken ct)
    {
        var now = MarketingQuietHours.TehranNow();
        if (!MarketingQuietHours.IsSmsAllowed(now)) return;
        var sender = await GetConfiguredSenderAsync(ct);
        if (sender == null) return;
        var smsTypeId = await GetSmsTypeIdAsync(ct);
        if (smsTypeId == 0) return;

        var candidates = await db.SavedSmsCampaigns.AsNoTracking()
            .Where(item => item.SendDate <= now && (item.RecurrenceType != 0 || item.SendDate > item.ScheduleCursor))
            .ToArrayAsync(ct);
        foreach (var candidate in candidates.Where(item => DueOccurrence(item, now).HasValue))
        {
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await db.AcquireTransactionLockAsync(TemplateLock(candidate.Id), cancellationToken: ct);
            var campaign = await db.SavedSmsCampaigns.AsNoTracking().SingleOrDefaultAsync(item => item.Id == candidate.Id, ct);
            if (campaign == null || DueOccurrence(campaign, now) is not DateTime occurrence) continue;
            if (!await IsPetTypeAvailableAsync(campaign.PetTypeId, ct)) continue;

            var recipients = await RecipientsAsync(campaign.PetTypeId, ct);
            var batch = AutomaticBatchPrefix + campaign.Id.ToString("N") + ":" + occurrence.Ticks.ToString(CultureInfo.InvariantCulture);
            var queuedAt = DateTime.Now;
            await EnqueueRowsAsync(recipients, campaign.Body, batch, sender, smsTypeId, queuedAt, queuedAt, ct);
            var lastScheduledAt = recipients.Length > 0 ? now : campaign.LastScheduledAt;
            await db.SavedSmsCampaigns.Where(item => item.Id == campaign.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.ScheduleCursor, occurrence)
                    .SetProperty(item => item.LastScheduledAt, lastScheduledAt), ct);
            await tx.CommitAsync(ct);
        }
    }

    private static DateTime? DueOccurrence(SavedSmsCampaign campaign, DateTime now)
    {
        if (campaign.SendDate is not DateTime anchor || anchor > now) return null;
        var occurrence = campaign.RecurrenceType == 0 ? anchor
            : PushScheduleService.GetMostRecentOccurrence((PushRecurrenceEnum)campaign.RecurrenceType, anchor, now);
        return occurrence > campaign.ScheduleCursor ? occurrence : null;
    }

    private static SavedSmsCampaignView ToView(SavedSmsCampaign item) => new(item.Id, item.Title, item.Body, item.PetTypeId,
        item.SendDate, item.RecurrenceType, item.RecurrenceType == 0 && item.SendDate <= item.ScheduleCursor,
        item.LastScheduledAt, item.Revision);

    private static string TemplateLock(Guid id) => "saved-sms-campaign:" + id.ToString("N");
}
