using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.PastilClubSrvs.LoyaltySrv
{
    public class ClubLoyaltyService : IClubLoyaltyService
    {
        private readonly IDataBaseContext _context;
        public ClubLoyaltyService(IDataBaseContext context) => _context = context;

        public async Task<ClubLoyaltySettings> SettingsAsync(CancellationToken cancellationToken = default)
        {
            var settings = await _context.ClubLoyaltySettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken)
                ?? new ClubLoyaltySettings();
            settings.AdditionalTiers = ReadAdditionalTiers(settings);
            return settings;
        }

        public async Task<ClubTierSummary> TierAsync(long userId, CancellationToken cancellationToken = default) =>
            await TierAsync(userId, await SettingsAsync(cancellationToken), cancellationToken);

        private async Task<ClubTierSummary> TierAsync(long userId, ClubLoyaltySettings settings, CancellationToken cancellationToken)
        {
            var now = DateTime.UtcNow;
            var start = now.AddDays(-settings.TierWindowDays);
            var totals = await _context.ClubOrderPointSnapshots.AsNoTracking()
                .Where(s => s.UserId == userId && !s.Reversed && s.CompletedAtUtc >= start && s.CompletedAtUtc <= now)
                .GroupBy(s => s.UserId)
                .Select(g => new { Count = g.Count(), Gross = g.Sum(s => s.Gross) })
                .SingleOrDefaultAsync(cancellationToken);
            var completedOrders = totals?.Count ?? 0;
            var completedGross = totals?.Gross ?? 0;
            var tier = ClubLoyaltyPolicy.Tier(completedOrders, completedGross, settings);
            var additionalIndex = Array.FindLastIndex(settings.AdditionalTiers,
                level => completedOrders >= level.MinimumOrders || completedGross >= level.MinimumGross);
            var additionalTier = additionalIndex >= 0 ? settings.AdditionalTiers[additionalIndex] : null;
            return new ClubTierSummary
            {
                // Existing clients read the base tier key. Additional tiers apply their own earning rate.
                Tier = tier, TierRateBps = additionalTier?.RateBps ?? ClubLoyaltyPolicy.Rate(tier, settings),
                AdditionalTierName = additionalTier?.Name,
                AdditionalTierLevel = additionalTier == null ? null : additionalIndex + 4,
                CompletedOrders = completedOrders, CompletedGross = completedGross,
                WindowDays = settings.TierWindowDays, SilverMinimumOrders = settings.SilverMinimumOrders,
                GoldMinimumOrders = settings.GoldMinimumOrders, GoldMinimumGross = settings.GoldMinimumGross,
                BronzeRateBps = settings.BronzeRateBps, SilverRateBps = settings.SilverRateBps,
                GoldRateBps = settings.GoldRateBps, PointValue = settings.PointValue
            };
        }

        public async Task CapturePaymentAsync(long userId, ClubPointSourceTypeEnum source, string sourceKey,
            double gross, double commission, double pastilDiscount, double paidItems,
            CancellationToken cancellationToken = default, string commissionSnapshotJson = null)
        {
            if (!ClubLoyaltyPolicy.IsOrder(source) || userId <= 0 || string.IsNullOrWhiteSpace(sourceKey))
                throw new ArgumentException("CLUB_POINT_ORDER_INVALID");
            var id = Key(source, sourceKey);
            if (_context.ClubOrderPointSnapshots.Local.Any(s => s.Id == id) ||
                await _context.ClubOrderPointSnapshots.AnyAsync(s => s.Id == id, cancellationToken)) return;
            var settings = await SettingsAsync(cancellationToken);
            var tier = await TierAsync(userId, settings, cancellationToken);
            var grossAmount = Money(gross);
            var commissionAmount = Money(commission);
            var discount = Money(pastilDiscount);
            var paid = Math.Min(grossAmount, Money(paidItems));
            var cap = ClubLoyaltyPolicy.Cap(grossAmount, commissionAmount, settings);
            var referrer = await _context.Users.AsNoTracking().Where(u => u.Id == userId &&
                u.ReferredByClinicId == null && u.ReferredByStoreId == null).Select(u => u.ReferredByUserId).SingleOrDefaultAsync(cancellationToken);
            _context.ClubOrderPointSnapshots.Add(new ClubOrderPointSnapshot
            {
                Id = id, UserId = userId, SourceType = source, SourceKey = sourceKey,
                Gross = grossAmount, Commission = commissionAmount, Cap = cap, DiscountTotal = discount, PaidItems = paid,
                CapBps = settings.CapBps, CapAmount = settings.CapAmount, CommissionShareBps = settings.CommissionShareBps,
                ProductReturnWindowDays = settings.ProductReturnWindowDays, CommissionSnapshotJson = commissionSnapshotJson,
                Tier = tier.Tier, TierRateBps = tier.TierRateBps, PointValue = settings.PointValue,
                MinimumPaidForPoints = settings.MinimumPaidForPoints,
                PointsToEarn = ClubLoyaltyPolicy.Points(paid, cap, discount, tier.TierRateBps, settings),
                SettingsVersion = settings.Version, PaidAtUtc = DateTime.UtcNow,
                ReferrerUserId = referrer == userId ? null : referrer, ReferralRateBps = settings.ReferralRateBps,
                ReferralMaximumPoints = settings.ReferralMaximumPoints, ReferralMinimumPaid = settings.ReferralMinimumPaid
            });
        }

        public async Task<long> CompleteAsync(long userId, ClubPointSourceTypeEnum source, string sourceKey,
            CancellationToken cancellationToken = default)
        {
            var id = Key(source, sourceKey);
            var snapshot = await _context.ClubOrderPointSnapshots.AsTracking()
                .SingleOrDefaultAsync(s => s.Id == id && s.UserId == userId, cancellationToken);
            if (snapshot == null || snapshot.Reversed || snapshot.Awarded) return 0;
            if (!snapshot.CompletedAtUtc.HasValue)
            {
                snapshot.CompletedAtUtc = DateTime.UtcNow;
                snapshot.AvailableAtUtc = source == ClubPointSourceTypeEnum.ProductOrder
                    ? snapshot.CompletedAtUtc.Value.AddDays(snapshot.ProductReturnWindowDays) : snapshot.CompletedAtUtc;
                await _context.SaveChangesAsync(cancellationToken);
            }
            return snapshot.AvailableAtUtc <= DateTime.UtcNow ? snapshot.PointsToEarn : 0;
        }

        public async Task ReverseAsync(long userId, ClubPointSourceTypeEnum source, string sourceKey,
            CancellationToken cancellationToken = default)
        {
            var id = Key(source, sourceKey);
            var snapshot = await _context.ClubOrderPointSnapshots.AsTracking()
                .SingleOrDefaultAsync(s => s.Id == id && s.UserId == userId, cancellationToken);
            if (snapshot == null || snapshot.Reversed) return;
            snapshot.Reversed = true;
            await _context.SaveChangesAsync(cancellationToken);
        }

        public static string Key(ClubPointSourceTypeEnum source, string key) => $"{(int)source}:{key.Trim()}";

        public async Task ReduceProductOrderAsync(Entities.Entities.ProductOrder order, CancellationToken cancellationToken = default)
        {
            var key = Key(ClubPointSourceTypeEnum.ProductOrder, order.Id);
            var snapshot = await _context.ClubOrderPointSnapshots.AsTracking()
                .SingleOrDefaultAsync(s => s.Id == key && s.UserId == order.UserId, cancellationToken);
            if (snapshot == null || snapshot.Awarded || snapshot.Reversed || snapshot.CommissionSnapshotJson == null) return;
            var rates = System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<long, int>>(snapshot.CommissionSnapshotJson);
            var amounts = ClubPaymentAmounts.Product(order);
            var commission = order.ProductOrderStores.Where(s => !s.Deleted).SelectMany(s => s.ProductOrderItems)
                .Where(i => !i.Deleted && i.Count > 0)
                .Sum(i => ClubLoyaltyPolicy.Portion(Money((i.BasePrice > 0 ? i.BasePrice : i.Price) * i.Count), rates[i.Id]));
            var credit = await _context.ClubPromotionalCreditUsages.Where(u => u.ReferenceKey == $"product-order:{order.Id}")
                .SumAsync(u => u.Amount, cancellationToken);
            snapshot.Gross = Money(amounts.Gross); snapshot.Commission = commission;
            snapshot.DiscountTotal = Money(amounts.Discount) + checked((long)decimal.Floor(credit));
            snapshot.PaidItems = Math.Max(0, Money(amounts.Paid) - checked((long)decimal.Floor(credit)));
            var frozen = new ClubLoyaltySettings { CapBps = snapshot.CapBps, CapAmount = snapshot.CapAmount,
                CommissionShareBps = snapshot.CommissionShareBps, PointValue = snapshot.PointValue, MinimumPaidForPoints = snapshot.MinimumPaidForPoints };
            snapshot.Cap = ClubLoyaltyPolicy.Cap(snapshot.Gross, commission, frozen);
            snapshot.PointsToEarn = ClubLoyaltyPolicy.Points(snapshot.PaidItems, snapshot.Cap, snapshot.DiscountTotal, snapshot.TierRateBps, frozen);
        }

        public async Task<Application.Common.Dto.Result.BaseResultDto<ClubLoyaltySettings>> UpdateSettingsAsync(
            ClubLoyaltySettings input, long adminId, CancellationToken cancellationToken = default)
        {
            if (!ClubLoyaltyPolicy.ValidSettings(input))
                return new(false, "CLUB_SETTINGS_INVALID", null);
            var current = await _context.ClubLoyaltySettings.AsTracking().SingleAsync(cancellationToken);
            if (current.Version != input.Version) return new(false, "CLUB_SETTINGS_VERSION_CONFLICT", null);
            var tiers = input.AdditionalTiers ?? ReadAdditionalTiers(current);
            if (!ClubLoyaltyPolicy.ValidAdditionalTiers(input, tiers))
                return new(false, "CLUB_SETTINGS_TIERS_INVALID", null);

            current.AdditionalTiers = tiers.Select(tier => tier with { Name = tier.Name.Trim() }).ToArray();
            current.AdditionalTiersJson = current.AdditionalTiers.Length == 0
                ? null : JsonSerializer.Serialize(current.AdditionalTiers);
            current.CapBps = input.CapBps; current.CapAmount = input.CapAmount; current.CommissionShareBps = input.CommissionShareBps;
            current.PointValue = input.PointValue; current.MinimumPaidForPoints = input.MinimumPaidForPoints;
            current.BronzeRateBps = input.BronzeRateBps; current.SilverRateBps = input.SilverRateBps; current.GoldRateBps = input.GoldRateBps;
            current.TierWindowDays = input.TierWindowDays; current.SilverMinimumOrders = input.SilverMinimumOrders;
            current.GoldMinimumOrders = input.GoldMinimumOrders; current.GoldMinimumGross = input.GoldMinimumGross;
            current.ProductReturnWindowDays = input.ProductReturnWindowDays;
            current.ReferralRateBps = input.ReferralRateBps; current.ReferralMaximumPoints = input.ReferralMaximumPoints;
            current.ReferralMinimumPaid = input.ReferralMinimumPaid;
            current.Version++; current.UpdatedAtUtc = DateTime.UtcNow; current.UpdatedByAdminId = adminId;
            try { await _context.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateConcurrencyException) { return new(false, "CLUB_SETTINGS_VERSION_CONFLICT", null); }
            return new(true, current);
        }

        private static ClubAdditionalTier[] ReadAdditionalTiers(ClubLoyaltySettings settings) =>
            settings.AdditionalTiersJson == null
                ? [] : JsonSerializer.Deserialize<ClubAdditionalTier[]>(settings.AdditionalTiersJson) ?? [];

        private static long Money(double value)
        {
            if (!double.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            return checked((long)Math.Floor(value));
        }
    }
}
