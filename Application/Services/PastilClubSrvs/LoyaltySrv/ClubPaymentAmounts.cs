using Application.Common.Helpers;
using Application.Services.Order.RebateSrv;
using Entities.Entities;
using System;
using System.Linq;

namespace Application.Services.PastilClubSrvs.LoyaltySrv
{
    public static class ClubPaymentAmounts
    {
        public static string ProductCommissionSnapshot(ProductOrder order) => System.Text.Json.JsonSerializer.Serialize(
            order.ProductOrderStores.Where(s => !s.Deleted).SelectMany(s => s.ProductOrderItems
                .Where(i => !i.Deleted && i.Count > 0).Select(i => new { i.Id, Rate = (int)decimal.Floor(s.Store.CommissionPercent * 100m) }))
                .ToDictionary(i => i.Id, i => i.Rate));
        // Targeted coupons have an explicit funding split; legacy global coupons are Pastil-funded.
        public static double PastilCoupon(Rebate rebate, double amount) => rebate?.TargetType != null
            ? (double)decimal.Floor((decimal)amount * (rebate.SiteFundedPercent ?? 0m) / 100m) : amount;

        public static double Commission(double gross, decimal percent) =>
            (double)decimal.Floor((decimal)gross * Math.Clamp(percent, 0m, 100m) / 100m);

        public static (double Commission, double PastilDiscount) Venue(Rebate rebate, double gross, decimal percent,
            double netSiteShare, double discount, bool serviceRebateQuoted)
        {
            if (!serviceRebateQuoted || !VenueServiceDiscounts.IsScoped(rebate))
                return (Commission(gross, percent), PastilCoupon(rebate, discount));

            var siteDiscount = VenueFundedRebateRules.DiscountParts(discount, VenueFundedRebateRules.SitePercent(rebate)).SiteDiscount;
            return (netSiteShare + siteDiscount, siteDiscount);
        }

        public static (double Gross, double Commission, double Discount, double Paid) Product(ProductOrder order)
        {
            var stores = order.ProductOrderStores.Where(s => !s.Deleted).ToList();
            var gross = stores.Sum(s => s.ProductOrderItems.Where(i => !i.Deleted && i.Count > 0)
                .Sum(i => (i.BasePrice > 0 ? i.BasePrice : i.Price) * i.Count));
            var commission = stores.Sum(s => s.ProductOrderItems.Where(i => !i.Deleted && i.Count > 0)
                .Sum(i => Commission((i.BasePrice > 0 ? i.BasePrice : i.Price) * i.Count, s.Store.CommissionPercent)));
            var discount = order.PastilFundedAmount + PastilCoupon(order.Rebate, order.RebatePrice) + order.ClubDeliveryDiscount + order.PastilDeliveryDiscount;
            return (gross, commission, discount, Math.Max(0, order.Price - order.RebatePrice));
        }
    }
}
