using Application.Services.Accounting.UserPetSrv;
using Entities.Entities.PastilAIField;
using Application.Common.Helpers;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv
{
    public partial class MessageAutomationService
    {
        private async Task CollectAccountsAsync(DateTime now, CancellationToken ct)
        {
            var registrationFrom = now.AddDays(-30);
            var giftUsers = _context.ClubRewardOffers.Where(o => o.ExpiresAt > DateTimeOffset.UtcNow &&
                (o.RewardTemplate.Name == "PetProfileGift" || o.RewardTemplate.Name == "PetProfileGiftUserReferral" || o.RewardTemplate.Name == "PetProfileGiftPartnerReferral"))
                .Select(o => o.UserId);
            var users = await _context.Users.AsNoTracking().Where(u => !u.Deleted && !u.Locked &&
                (u.CreateDate >= registrationFrom || giftUsers.Contains(u.Id)))
                .Select(u => new { u.Id, u.FirstName, u.CreateDate }).ToListAsync(ct);
            foreach (var user in users)
            {
                var gift = (await _gift.GetStatusAsync(user.Id, ct))?.Data;
                if (gift == null) continue;
                var key = "onboarding:" + user.Id;
                var age = now - user.CreateDate;
                if (gift.Status == PetProfileGiftStatusEnum.NoPet && age >= TimeSpan.FromDays(1))
                    Add("PushAutomationONB2", user.Id, key + (age >= TimeSpan.FromDays(7) ? ":no-pet-day7" : ":no-pet-day1"), "/pet/add", marketing: true,
                        valid: async () => (await _gift.GetStatusAsync(user.Id, ct))?.Data?.Status == PetProfileGiftStatusEnum.NoPet,
                        tokens: new[] { user.FirstName, gift.Amount.ToString("N0") });
                if (gift.Status == PetProfileGiftStatusEnum.Incomplete && age >= TimeSpan.FromDays(1))
                {
                    var name = await _context.UserPets.Where(p => p.Id == gift.FirstUserPetId).Select(p => p.Name).FirstOrDefaultAsync(ct);
                    var fields = string.Join("، ", gift.MissingFields.Select(x => x switch { "picture" => "عکس", "name" => "نام", "breed" => "نژاد", "birthday" => "تاریخ تولد", "petType" => "نوع پت", _ => "اطلاعات پروفایل" }).Distinct());
                    Add("PushAutomationONB3", user.Id, key + ":incomplete:" + gift.FirstUserPetId, "/pet/" + gift.FirstUserPetId,
                        marketing: true, valid: async () => (await _gift.GetStatusAsync(user.Id, ct))?.Data?.Status == PetProfileGiftStatusEnum.Incomplete,
                        tokens: new[] { fields, name, gift.Amount.ToString("N0") });
                }
                if (gift.Status == PetProfileGiftStatusEnum.Ready && gift.OfferId.HasValue)
                {
                    var created = await _context.ClubRewardOffers.Where(o => o.Id == gift.OfferId.Value).Select(o => o.CreateDate).FirstAsync(ct);
                    if (DateTime.UtcNow >= created.AddDays(1))
                        Add("PushAutomationGiftActivationReminder", user.Id, key + ":activate:" + gift.OfferId, "/club", marketing: true,
                            valid: async () => (await _gift.GetStatusAsync(user.Id, ct))?.Data?.Status == PetProfileGiftStatusEnum.Ready);
                }
                if (gift.Status == PetProfileGiftStatusEnum.Activated && gift.CreditRemaining > 0 && gift.CreditExpiresAt > DateTimeOffset.UtcNow)
                {
                    var remaining = gift.CreditExpiresAt.Value - DateTimeOffset.UtcNow;
                    var redeemed = await _context.ClubRewardRedemptions.AsNoTracking().Where(r => r.RewardOfferId == gift.OfferId).Select(r => (DateTimeOffset?)r.RedeemedDate).FirstOrDefaultAsync(ct);
                    if (redeemed.HasValue && DateTimeOffset.UtcNow >= redeemed.Value.AddDays(2) &&
                        !await HasPurchaseSinceAsync(user.Id, redeemed.Value.LocalDateTime, ct))
                        Add("PushAutomationONB5", user.Id, key + ":first-purchase:" + gift.OfferId + (DateTimeOffset.UtcNow >= redeemed.Value.AddDays(14) ? ":second" : ":first"), "/", marketing: true,
                            valid: async () => !await HasPurchaseSinceAsync(user.Id, redeemed.Value.LocalDateTime, ct), tokens: new[] { user.FirstName });
                    if (remaining <= TimeSpan.FromDays(7))
                        Add(remaining <= TimeSpan.FromDays(1) ? "PushAutomationONB6Variant2" : "PushAutomationONB6", user.Id,
                            key + ":expiry:" + gift.OfferId + (remaining <= TimeSpan.FromDays(1) ? ":last" : ":week"), "/club", marketing: true, priority: 10,
                            tokens: new[] { gift.CreditRemaining.Value.ToString("N0"), gift.CreditExpiresAt.Value.ToOffset(TimeSpan.FromMinutes(210)).DateTime.ToJalaliDateTime() });
                }
            }

            var utc = DateTime.UtcNow;
            var end = utc.AddDays(3);
            var subscriptions = await _context.PastilAiSubscriptions.AsNoTracking()
                .Where(s => s.Status == PastilAiSubscriptionStatus.Active && s.EndDateUtc > utc && s.EndDateUtc <= end &&
                    !_context.PastilAiSubscriptions.Any(n => n.UserId == s.UserId && n.Status == PastilAiSubscriptionStatus.Active && n.EndDateUtc > s.EndDateUtc))
                .Select(s => new { s.Id, s.UserId, s.EndDateUtc }).ToListAsync(ct);
            foreach (var sub in subscriptions)
                Add("PushAutomationPAY4", sub.UserId, "ai-expiry:" + sub.Id + (sub.EndDateUtc <= utc.AddDays(1) ? ":last" : ":three"), "/ai", marketing: true,
                    tokens: new[] { sub.EndDateUtc.Value.AddMinutes(210).ToJalaliDateTime() });

            // Inactivity is based on the latest activity of any type, including token refresh/login;
            // a heartbeat/session_start alone must not cause a false win-back.
            var inactive = await _context.UserActivityEvents.AsNoTracking().GroupBy(e => e.UserId)
                .Select(g => new { UserId = g.Key, Last = g.Max(e => e.CreateDate) })
                .Where(x => x.Last <= utc.AddDays(-14) && x.Last > utc.AddDays(-30)).ToListAsync(ct);
            foreach (var item in inactive)
            {
                if (await _context.UserTokens.AsNoTracking().AnyAsync(t => t.UserId == item.UserId && t.CreateDate > item.Last, ct)) continue;
                Add("PushAutomationWIN1", item.UserId, "winback:" + item.Last.Ticks, "/", marketing: true, priority: 50,
                    valid: async () => !await _context.UserActivityEvents.AsNoTracking().AnyAsync(e => e.UserId == item.UserId && e.CreateDate > item.Last, ct));
            }
        }

        private async Task<bool> HasPurchaseSinceAsync(long user, DateTime since, CancellationToken ct)
        {
            if (await _context.Payments.AnyAsync(p => p.UserId == user && p.IsSuccess == true && p.CreateDate >= since && p.CallBackTypeLabel != "Wallet" && p.CallBackTypeLabel != "PastilAI", ct)) return true;
            if (await _context.ProductOrders.AnyAsync(o => o.UserId == user && o.IsPaid && !o.Deleted && o.CreateDate >= since, ct)) return true;
            if (await _context.ClinicReserves.AnyAsync(r => r.BookerId == user && r.IsReserved && !r.IsCancel && r.PaidDate >= since, ct)) return true;
            if (await _context.CoachReserves.AnyAsync(r => r.BookerId == user && r.IsReserved && !r.IsCancel && r.PaidDate >= since, ct)) return true;
            return await _context.GroomerReserves.AnyAsync(r => r.BookerId == user && r.IsReserved && !r.IsCancel && r.PaidDate >= since, ct);
        }
    }
}
