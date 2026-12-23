using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Sms;
using Application.Common.Interface;
using Application.Common.Security;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Setting.SmsSrv;

public sealed record SmsCampaignInput(Guid RequestId, long? PetTypeId, string Body, DateTimeOffset? SendAt, string ExpectedSender,
    Guid? CampaignId = null, int? CampaignRevision = null);
public sealed record SmsCampaignPet(long Id, string Name);
public sealed record SmsCampaignOptions(string Sender, SmsCampaignPet[] Pets, int? RecipientCount);
public sealed record SmsCampaignStatus(int Total, int Pending, int Accepted, int Rejected, int Unknown);

public sealed partial class SmsCampaignService
{
    private readonly IDataBaseContext db;
    private readonly IConfiguration configuration;

    public SmsCampaignService(IDataBaseContext db, IConfiguration configuration)
    {
        this.db = db;
        this.configuration = configuration;
    }

    internal const string Label = "AdminSmsCampaign";
    internal const string UnknownResult = "KAVENEGAR_RESULT_UNKNOWN";
    private const string MissingSender = "خط ارسال متن آزاد کاوه‌نگار برای کمپین تنظیم نشده است.";
    private const int MaxBodyLength = 1800;

    public async Task<BaseResultDto<SmsCampaignOptions>> GetOptionsAsync(long actor, long? petTypeId, bool preview, CancellationToken ct)
    {
        if (!await IsAdminAsync(actor, ct)) return Fail<SmsCampaignOptions>(Resource.Notification.AccessDenied);

        var pets = await db.Pets.AsNoTracking().Where(p => p.Active && !p.Deleted)
            .OrderBy(p => p.Priority).ThenBy(p => p.Name).Select(p => new SmsCampaignPet(p.Id, p.Name)).ToArrayAsync(ct);
        if (petTypeId.HasValue && !pets.Any(p => p.Id == petTypeId.Value))
            return Fail<SmsCampaignOptions>("نوع پت معتبر نیست.");

        var sender = await GetConfiguredSenderAsync(ct);
        int? count = preview ? (await RecipientsAsync(petTypeId, ct)).Length : null;
        return new(true, new SmsCampaignOptions(sender?.Number, pets, count));
    }

    public async Task<BaseResultDto<SmsCampaignStatus>> GetStatusAsync(long actor, Guid requestId, CancellationToken ct)
    {
        if (!await IsAdminAsync(actor, ct)) return Fail<SmsCampaignStatus>(Resource.Notification.AccessDenied);
        var status = await ReadStatusAsync(BatchKey(actor, requestId), ct);
        return status == null ? Fail<SmsCampaignStatus>("کمپین پیدا نشد.") : new(true, status);
    }

    public async Task<BaseResultDto<SmsCampaignStatus>> QueueAsync(long actor, SmsCampaignInput input, CancellationToken ct)
    {
        if (!await IsAdminAsync(actor, ct)) return Fail<SmsCampaignStatus>(Resource.Notification.AccessDenied);
        if (input == null || input.RequestId == Guid.Empty) return Fail<SmsCampaignStatus>("شناسهٔ درخواست ارسال معتبر نیست.");
        var key = BatchKey(actor, input.RequestId);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await db.AcquireTransactionLockAsync("admin-sms-campaign:" + key, cancellationToken: ct);
        var previous = await ReadStatusAsync(key, ct);
        if (previous != null) return new(true, previous);

        var body = input.Body?.Trim();
        var petTypeId = input.PetTypeId;
        if (input.CampaignId is Guid campaignId)
        {
            await db.AcquireTransactionLockAsync(TemplateLock(campaignId), cancellationToken: ct);
            var campaign = await db.SavedSmsCampaigns.SingleOrDefaultAsync(item => item.Id == campaignId, ct);
            if (campaign == null || campaign.Revision != input.CampaignRevision)
                return Fail<SmsCampaignStatus>("کمپین تغییر کرده است. فهرست را دوباره باز کنید و ارسال را بررسی کنید.");
            body = campaign.Body;
            petTypeId = campaign.PetTypeId;
        }
        if (string.IsNullOrEmpty(body) || body.Length > MaxBodyLength)
            return Fail<SmsCampaignStatus>("متن پیامک باید بین ۱ تا ۱۸۰۰ نویسه باشد.");

        var now = DateTimeOffset.Now;
        if (input.SendAt is { } sendAt && sendAt <= now)
            return Fail<SmsCampaignStatus>("زمان ارسال باید در آینده باشد.");
        if (!await IsPetTypeAvailableAsync(petTypeId, ct))
            return Fail<SmsCampaignStatus>("نوع پت معتبر نیست.");

        var sender = await GetConfiguredSenderAsync(ct);
        if (sender == null) return Fail<SmsCampaignStatus>(MissingSender);
        if (!string.Equals(sender.Number, input.ExpectedSender, StringComparison.Ordinal))
            return Fail<SmsCampaignStatus>("خط فرستنده تغییر کرده است. مخاطبان و خط را دوباره بررسی کنید.");
        var smsTypeId = await GetSmsTypeIdAsync(ct);
        if (smsTypeId == 0) return Fail<SmsCampaignStatus>("نوع پیامک کمپین در پایگاه داده ثبت نشده است.");

        var recipients = await RecipientsAsync(petTypeId, ct);
        if (recipients.Length == 0) return Fail<SmsCampaignStatus>("شمارهٔ قابل ارسال برای این مخاطبان پیدا نشد.");

        await EnqueueRowsAsync(recipients, body, key, sender, smsTypeId, input.SendAt?.LocalDateTime ?? now.LocalDateTime, now.LocalDateTime, ct);
        await tx.CommitAsync(ct);
        return new(true, new SmsCampaignStatus(recipients.Length, recipients.Length, 0, 0, 0));
    }

    private async Task EnqueueRowsAsync(string[] recipients, string body, string key, SmsNumber sender, long smsTypeId,
        DateTime scheduledAt, DateTime createdAt, CancellationToken ct)
    {
        var senderId = sender.Id.ToString(CultureInfo.InvariantCulture);
        foreach (var chunk in recipients.Chunk(500))
        {
            var messages = chunk.Select(mobile => new Sms
            {
                SmsTypeId = smsTypeId,
                Receptor = mobile,
                Sender = sender.Number,
                Body = body,
                Token1 = key,
                Token3 = senderId,
                CreateDate = createdAt,
                SendDate = scheduledAt,
            }).ToArray();
            db.Smses.AddRange(messages);
            await db.SaveChangesAsync(ct);
            foreach (var message in messages) db.Entry(message).State = EntityState.Detached;
        }

    }

    private Task<long> GetSmsTypeIdAsync(CancellationToken ct) => db.MessageTypes
        .Where(type => type.Label == Label).Select(type => type.Id).FirstOrDefaultAsync(ct);

    private async Task<bool> IsPetTypeAvailableAsync(long? petTypeId, CancellationToken ct) => petTypeId == null
        || await db.Pets.AnyAsync(p => p.Id == petTypeId && p.Active && !p.Deleted, ct);

    private Task<bool> IsAdminAsync(long actor, CancellationToken ct) => db.Users.AnyAsync(user =>
        user.Id == actor && SuperAdminIdentity.AdminRoleIds.Contains(user.RoleId) && !user.Deleted && !user.Locked, ct);

    private async Task<SmsNumber> GetConfiguredSenderAsync(CancellationToken ct)
    {
        if (!long.TryParse(configuration["SmsCampaign:SenderNumberId"], out var id) || id <= 0) return null;
        return await DirectSenders(db).SingleOrDefaultAsync(sender => sender.Id == id, ct);
    }

    internal static IQueryable<SmsNumber> DirectSenders(IDataBaseContext context) => context.SmsNumbers.AsNoTracking()
        .Include(sender => sender.SmsProvider).Where(sender => sender.SmsProvider.Label == nameof(SmsProviderEnum.Kavenegar)
            && sender.ApiKey != null && sender.ApiKey != "" && sender.Number != null && sender.Number != ""
            && sender.SmsProvider.ServiceUrl != null && sender.SmsProvider.ServiceUrl != "");

    internal static IQueryable<string> RecipientMobiles(IDataBaseContext context, long? petTypeId)
    {
        var customers = context.Users.AsNoTracking().Where(user => user.RoleId == (long)RoleEnum.Customer
            && !user.Deleted && !user.Locked && user.Mobile != null && user.Mobile != "");
        if (petTypeId is long id)
        {
            var pets = context.UserPets.Where(pet => pet.Active && !pet.Deleted);
            customers = customers.Where(user => pets.Any(pet => pet.UserId == user.Id && pet.PetId == id)
                || !pets.Any(pet => pet.UserId == user.Id));
        }
        return customers.Select(user => user.Mobile);
    }

    private async Task<string[]> RecipientsAsync(long? petTypeId, CancellationToken ct)
    {
        var mobiles = await RecipientMobiles(db, petTypeId).ToListAsync(ct);
        return mobiles.Select(SuperAdminIdentity.NormalizeMobile)
            .Where(mobile => mobile.Length == 11 && mobile.StartsWith("09", StringComparison.Ordinal)
                && mobile.All(digit => digit is >= '0' and <= '9'))
            .Distinct(StringComparer.Ordinal).ToArray();
    }

    private async Task<SmsCampaignStatus> ReadStatusAsync(string key, CancellationToken ct)
    {
        var stale = DateTime.Now.AddMinutes(-5);
        var counts = await db.Smses.AsNoTracking().Where(sms => sms.SmsType.Label == Label && sms.Token1 == key)
            .GroupBy(_ => 1).Select(rows => new
            {
                Total = rows.Count(),
                Accepted = rows.Count(sms => sms.Status == true),
                Rejected = rows.Count(sms => sms.Status == false && sms.StatusText != UnknownResult),
                Unknown = rows.Count(sms => sms.StatusText == UnknownResult
                    || (sms.Status == null && sms.IsSend && sms.SentDate < stale)),
            }).SingleOrDefaultAsync(ct);

        return counts == null ? null : new SmsCampaignStatus(counts.Total,
            counts.Total - counts.Accepted - counts.Rejected - counts.Unknown, counts.Accepted, counts.Rejected, counts.Unknown);
    }

    private static string BatchKey(long actor, Guid requestId) => actor.ToString(CultureInfo.InvariantCulture) + ":" + requestId.ToString("N");
    private static BaseResultDto<T> Fail<T>(string message) => new(false, message, default);
}
