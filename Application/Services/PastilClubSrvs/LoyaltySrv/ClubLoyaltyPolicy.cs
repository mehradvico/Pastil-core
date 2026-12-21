using Entities.Entities.PastilClubField;
using System;
using System.Collections.Generic;

namespace Application.Services.PastilClubSrvs.LoyaltySrv
{
    public static class ClubLoyaltyPolicy
    {
        public static bool ValidSettings(ClubLoyaltySettings s) => s != null && s.Version > 0 &&
            s.CapBps is >= 0 and <= 10000 && s.CommissionShareBps is >= 0 and <= 10000 && s.CapAmount >= 0 &&
            s.PointValue > 0 && s.MinimumPaidForPoints >= 0 && s.TierWindowDays is > 0 and <= 3650 &&
            s.SilverMinimumOrders > 0 && s.GoldMinimumOrders > s.SilverMinimumOrders && s.GoldMinimumGross > 0 &&
            s.BronzeRateBps is >= 0 and <= 10000 && s.SilverRateBps >= s.BronzeRateBps && s.SilverRateBps <= 10000 &&
            s.GoldRateBps >= s.SilverRateBps && s.GoldRateBps <= 10000 && s.ProductReturnWindowDays is >= 0 and <= 365 &&
            s.ReferralRateBps is >= 0 and <= 10000 && s.ReferralMaximumPoints >= 0 && s.ReferralMinimumPaid >= 0;

        public static bool ValidAdditionalTiers(ClubLoyaltySettings settings, ClubAdditionalTier[] tiers)
        {
            var previousRate = settings.GoldRateBps;
            var previousOrders = settings.GoldMinimumOrders;
            var previousGross = settings.GoldMinimumGross;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var tier in tiers)
            {
                if (tier == null || string.IsNullOrWhiteSpace(tier.Name) || tier.Name.Trim().Length > 80 ||
                    !names.Add(tier.Name.Trim()) || tier.RateBps < previousRate || tier.RateBps > 10000 ||
                    (tier.MinimumOrders == null && tier.MinimumGross == null) ||
                    (tier.MinimumOrders is int orders && orders <= previousOrders) ||
                    (tier.MinimumGross is long gross && gross <= previousGross))
                    return false;

                previousRate = tier.RateBps;
                previousOrders = tier.MinimumOrders ?? previousOrders;
                previousGross = tier.MinimumGross ?? previousGross;
            }
            return true;
        }

        public static string Tier(int completedOrders, long gross, ClubLoyaltySettings settings) =>
            completedOrders >= settings.GoldMinimumOrders || gross >= settings.GoldMinimumGross ? "GOLD" :
            completedOrders >= settings.SilverMinimumOrders ? "SILVER" : "BRONZE";

        public static int Rate(string tier, ClubLoyaltySettings settings) => tier switch
        {
            "GOLD" => settings.GoldRateBps,
            "SILVER" => settings.SilverRateBps,
            _ => settings.BronzeRateBps
        };

        public static long Portion(long amount, int bps) => checked((long)((Int128)amount * bps / 10000));

        public static long Cap(long gross, long commission, ClubLoyaltySettings settings) =>
            Math.Min(Math.Min(Portion(gross, settings.CapBps), settings.CapAmount),
                Portion(commission, settings.CommissionShareBps));

        public static long Points(long paidItems, long cap, long discountTotal, int rateBps, ClubLoyaltySettings settings)
        {
            if (paidItems < settings.MinimumPaidForPoints) return 0;
            return Math.Min(Portion(paidItems, rateBps), Math.Max(0, cap - discountTotal)) / settings.PointValue;
        }

        public static ClubIncentiveBreakdown Compute(long gross, long commission, long coupon, long shippingFee,
            bool freeShipping, long credit, string tier, ClubLoyaltySettings settings)
        {
            if (gross < 0 || commission < 0 || coupon < 0 || shippingFee < 0 || credit < 0)
                throw new ArgumentOutOfRangeException(nameof(gross));
            var cap = Cap(gross, commission, settings);
            var couponApplied = Math.Min(coupon, Math.Min(gross, cap));
            var shippingApplied = freeShipping && shippingFee > 0 && shippingFee <= cap - couponApplied ? shippingFee : 0;
            var creditApplied = Math.Min(credit, Math.Min(cap - couponApplied - shippingApplied, gross - couponApplied));
            var paid = gross - couponApplied - creditApplied;
            return new ClubIncentiveBreakdown(cap, couponApplied, shippingApplied, creditApplied, paid,
                Points(paid, cap, couponApplied + shippingApplied + creditApplied, Rate(tier, settings), settings));
        }

        public static bool IsOrder(ClubPointSourceTypeEnum source) => source is
            ClubPointSourceTypeEnum.ProductOrder or 
            ClubPointSourceTypeEnum.PansionReservation or ClubPointSourceTypeEnum.GroomerReservation or
            ClubPointSourceTypeEnum.ClinicReservation or ClubPointSourceTypeEnum.CoachReservation or
            ClubPointSourceTypeEnum.SchoolReservation;
    }

    public record ClubIncentiveBreakdown(long Cap, long Coupon, long Shipping, long Credit, long PaidItems, long Points);
}
