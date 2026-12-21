using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.PastilClubSrvs.PetProfileSrv.Iface;
using Application.Services.PastilClubSrvs.RewardRedemptionSrv.Iface;
using Entities.Entities;
using Entities.Entities.PastilClubField;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.PastilClubSrvs.YaldaSrv;

public sealed record YaldaResult(int Prize, int Slice, string Title, DateTimeOffset? ExpiresAt);
public sealed record YaldaOpening(Guid SessionId, bool NeedsPet, long? PetId, string ReferralCode, int Friends, int ExtraChances);
public sealed record YaldaFriend(string FirstName, DateTime RegisteredAt, bool Counted);
public sealed record YaldaReferrals(int Total, int Counted, int Needed, int BonusMelons,
    int Page, int PageSize, IReadOnlyList<YaldaFriend> Friends);

public interface IClubYaldaService
{
    Task<BaseResultDto<YaldaOpening>> OpenAsync(long userId, Guid sessionId, CancellationToken cancellationToken);
    Task<BaseResultDto> DismissAsync(long userId, Guid sessionId, CancellationToken cancellationToken);
    Task<BaseResultDto<YaldaResult>> DrawAsync(long userId, Guid sessionId, int slice, CancellationToken cancellationToken);
    Task<BaseResultDto<YaldaReferrals>> ReferralsAsync(long userId, int page, int pageSize, CancellationToken cancellationToken);
}

public sealed class ClubYaldaService(
    IDataBaseContext context,
    IClubRewardRedemptionService redemptions,
    IClubPetProfileCompletionService completion,
    IConfiguration configuration) : IClubYaldaService
{
    private const int Year = 1405;
    private const int FriendsPerMelon = 3;
    private const int Unripe = 8;
    // نیمه‌شب اول دی به وقت تهران. اعتبار جوایز در ابتدای هشتم دی تمام می‌شود.
    private static readonly DateTimeOffset DrawEnd = new(2026, 12, 22, 0, 0, 0, TimeSpan.FromMinutes(210));
    private static readonly DateTimeOffset BenefitEnd = DrawEnd.AddDays(7);
    private bool Active => configuration.GetValue<bool>("Yalda:Enabled") && DateTimeOffset.UtcNow < DrawEnd;
    private IQueryable<DateTimeOffset?> CampaignStart => context.ClubRewardTemplates
        .Where(t => t.Name == $"Yalda{Year}-3").Select(t => t.StartDate);

    public async Task<BaseResultDto<YaldaOpening>> OpenAsync(long userId, Guid sessionId, CancellationToken cancellationToken)
    {
        if (userId <= 0 || sessionId == Guid.Empty || !Active)
            return new(true, null);

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await LockUserAsync(userId, cancellationToken);
        if (!Active) return new(true, null);
        var chances = context.ClubYaldaParticipations.Where(p => p.Year == Year && p.UserId == userId);
        var starts = CampaignStart;
        var user = await context.Users.AsNoTracking()
            .Where(u => u.Id == userId && !u.Deleted && !u.Locked)
            .Select(u => new
            {
                u.ReferralCode,
                LastChance = chances.Max(p => (int?)p.Chance),
                RegistrationStart = starts.FirstOrDefault()
            }).SingleOrDefaultAsync(cancellationToken);
        if (user == null) return new(true, null);

        var pets = await ActivePets().Where(p => p.UserId == userId).OrderBy(p => p.Id).ToListAsync(cancellationToken);
        var needsPet = !pets.Any(completion.IsComplete);
        // A close only ends the current visit. Resume the same private ticket, including
        // previously dismissed rows, even if another tab has already opened it.
        var entry = user.LastChance.HasValue
            ? await chances.AsTracking()
                .Where(p => p.SessionId == sessionId || (p.DrawnAt == null && (needsPet ? p.Chance == 0 : p.Chance > 0)))
                .OrderByDescending(p => p.SessionId == sessionId).ThenBy(p => p.Chance)
                .FirstOrDefaultAsync(cancellationToken)
            : null;
        if (entry?.DrawnAt != null || (needsPet && user.LastChance > 0))
            return new(true, null);
        var friends = needsPet || !user.RegistrationStart.HasValue ? 0
            : (await QualifiedIdsAsync(InvitedUsers(userId, user.RegistrationStart.Value), cancellationToken)).Count;
        // A configured grant raises the lifetime cap once. Reopening or restarting
        // the API cannot replenish it, and earned referral chances remain separate.
        var grant = Math.Clamp(configuration.GetValue<int>($"Yalda:ExtraChances:{userId}"), 0, 1);
        var earned = 1 + grant + friends / FriendsPerMelon;
        var chance = entry?.Chance ?? (needsPet ? 0 : (user.LastChance ?? 0) + 1);
        if (chance > earned || (chance == 0) != needsPet) return new(true, null);

        if (entry == null)
        {
            context.ClubYaldaParticipations.Add(new ClubYaldaParticipation
            {
                Year = Year, UserId = userId, Chance = chance, SessionId = sessionId, OpenedAt = DateTimeOffset.UtcNow,
                // Keep the roll private and stable even if granting the reward fails and is retried.
                DrawTicket = needsPet ? null : RandomNumberGenerator.GetInt32(1000)
            });
        }
        else
        {
            sessionId = entry.SessionId;
            entry.DismissedAt = null;
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(true, new YaldaOpening(sessionId, needsPet, needsPet ? pets.FirstOrDefault()?.Id : null,
            user.ReferralCode, friends, needsPet ? 0 : earned - chance));
    }

    private IQueryable<UserPet> ActivePets() =>
        context.UserPets.AsNoTracking().Where(p => p.Active && !p.Deleted);

    // Registration stores CreateDate using DateTime.Now. Only completed account
    // registrations attributed to this user by the referral service are visible.
    private IQueryable<User> InvitedUsers(long userId, DateTimeOffset start)
    {
        var registrationStart = start.LocalDateTime;
        return context.Users.AsNoTracking().Where(u => u.ReferredByUserId == userId && u.Id != userId &&
            u.RegistrationReferralSource == RegistrationReferralSource.Acquaintances &&
            u.UsedReferralCode != null && !u.Deleted && !u.Locked && u.CreateDate >= registrationStart);
    }

    private async Task<HashSet<long>> QualifiedIdsAsync(IQueryable<User> invited, CancellationToken cancellationToken)
    {
        var userIds = invited.Select(u => u.Id);
        var pets = await ActivePets()
            .Where(p => userIds.Contains(p.UserId))
            .Select(p => new UserPet
            {
                UserId = p.UserId, Active = p.Active, Name = p.Name, PetId = p.PetId,
                PictureId = p.PictureId, PetBreedId = p.PetBreedId, Birthday = p.Birthday
            }).ToListAsync(cancellationToken);
        return pets.Where(completion.IsComplete).Select(p => p.UserId).ToHashSet();
    }

    public async Task<BaseResultDto<YaldaReferrals>> ReferralsAsync(long userId, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (userId <= 0 || !Active) return new(true, null);
        var start = await CampaignStart.FirstOrDefaultAsync(cancellationToken);
        if (!start.HasValue) return new(true, null);
        var invited = InvitedUsers(userId, start.Value);
        var total = await invited.CountAsync(cancellationToken);
        pageSize = pageSize == 10 ? 10 : 20;
        page = Math.Clamp(page, 1, Math.Max(1, (total + pageSize - 1) / pageSize));
        var qualified = await QualifiedIdsAsync(invited, cancellationToken);
        var rows = await invited.OrderByDescending(u => u.CreateDate).ThenByDescending(u => u.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new { u.Id, u.FirstName, u.CreateDate }).ToListAsync(cancellationToken);
        var friends = rows.Select(u => new YaldaFriend(u.FirstName, u.CreateDate, qualified.Contains(u.Id))).ToList();
        return new(true, new YaldaReferrals(total, qualified.Count, FriendsPerMelon - qualified.Count % FriendsPerMelon,
            qualified.Count / FriendsPerMelon, page, pageSize, friends));
    }

    public async Task<BaseResultDto> DismissAsync(long userId, Guid sessionId, CancellationToken cancellationToken)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var entry = await LockEntryAsync(userId, sessionId, cancellationToken);
        if (entry != null && entry.SessionId == sessionId && entry.DrawnAt == null && entry.DismissedAt == null)
        {
            entry.DismissedAt = DateTimeOffset.UtcNow;
            await context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return new(true);
    }

    public async Task<BaseResultDto<YaldaResult>> DrawAsync(long userId, Guid sessionId, int slice, CancellationToken cancellationToken)
    {
        if (slice is < 1 or > 8 || sessionId == Guid.Empty || userId <= 0)
            return new(false, Resource.Notification.InvalidData, null);

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var entry = await LockEntryAsync(userId, sessionId, cancellationToken);
        if (entry == null || entry.Chance == 0)
            return new(false, "فرصت انتخاب قاچ برای این حساب تمام شده است.", null);

        // پاسخ تکراری پس از قطع ارتباط باید همان نتیجهٔ ذخیره‌شده باشد، حتی برای هندوانهٔ کال.
        if (entry.DrawnAt.HasValue)
        {
            var previous = await context.ClubRewardRedemptions.AsNoTracking()
                .Where(r => r.Id == entry.RewardRedemptionId && r.UserId == userId)
                .Select(r => r.RewardTemplate.Title).FirstOrDefaultAsync(cancellationToken);
            return Result(entry, previous);
        }
        if (!Active)
            return new(false, "مهلت انتخاب قاچ به پایان رسیده است.", null);
        var pets = await ActivePets().Where(p => p.UserId == userId && !p.User.Locked && !p.User.Deleted)
            .ToListAsync(cancellationToken);
        if (!pets.Any(completion.IsComplete))
            return new(false, "اول پروفایل پتت رو کامل کن.", null);

        var now = DateTimeOffset.UtcNow;
        var prize = PickPrize(entry.DrawTicket.Value);
        string title = null;
        if (prize != Unripe)
        {
            var template = await context.ClubRewardTemplates.AsNoTracking()
                .SingleAsync(t => t.Name == $"Yalda{Year}-{prize}", cancellationToken);
            var offer = new ClubRewardOffer
            {
                UserId = userId,
                RewardTemplateId = template.Id,
                SourceType = ClubRewardOfferSourceEnum.Yalda,
                Status = ClubRewardOfferStatusEnum.Approved,
                PointCostSnapshot = 0,
                ApprovedDate = now,
                GeneratedDate = now,
                ExpiresAt = BenefitEnd,
                CreateDate = now.UtcDateTime
            };
            context.ClubRewardOffers.Add(offer);
            await context.SaveChangesAsync(cancellationToken);
            var granted = await redemptions.RedeemAsync(userId, offer.Id, cancellationToken);
            if (!granted.IsSuccess)
                return new(false, "ثبت جایزه در کلاب انجام نشد. دوباره تلاش کن.", null);
            entry.RewardRedemptionId = granted.Data.Id;
            title = granted.Data.RewardTitle;
        }

        // Another tab may have closed this same chance during selection.
        entry.DismissedAt = null;
        entry.DrawnAt = now;
        entry.Prize = prize;
        entry.Slice = slice;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result(entry, title);
    }

    private Task LockUserAsync(long userId, CancellationToken cancellationToken) =>
        context.AcquireTransactionLockAsync($"club:yalda:{Year}:{userId}", cancellationToken: cancellationToken);

    private async Task<ClubYaldaParticipation> LockEntryAsync(long userId, Guid sessionId, CancellationToken cancellationToken)
    {
        await LockUserAsync(userId, cancellationToken);
        return await context.ClubYaldaParticipations.AsTracking()
            .SingleOrDefaultAsync(p => p.Year == Year && p.UserId == userId && p.SessionId == sessionId, cancellationToken);
    }

    // هر واحد یک‌دهم درصد است. برای آرایشگاه و چکاپ هیچ بازه‌ای وجود ندارد.
    private static int PickPrize(int ticket) => ticket switch
    {
        < 5 => 3,     // پت‌رسان ۰٫۵٪
        < 20 => 4,    // خرید ۱٫۵٪
        < 120 => 5,   // اعتبار ۱۰۰ هزار تومانی ۱۰٪
        < 250 => 6,   // اعتبار ۵۰ هزار تومانی ۱۳٪
        < 500 => 7,   // هوش مصنوعی ۲۵٪
        _ => Unripe   // کال ۵۰٪
    };

    private static BaseResultDto<YaldaResult> Result(ClubYaldaParticipation entry, string title) =>
        new(true, new YaldaResult(entry.Prize.Value, entry.Slice.Value, title, entry.Prize == Unripe ? null : BenefitEnd));
}
