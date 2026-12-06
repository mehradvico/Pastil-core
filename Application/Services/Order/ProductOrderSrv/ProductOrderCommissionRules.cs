using Entities.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using Entities.Entities.PastilClubField;

namespace Application.Services.Order.ProductOrderSrv
{
    public sealed record ProductOrderCommissionBreakdown(
        decimal Store, decimal SitePure, decimal Delivery,
        decimal PastilFunded, decimal ProviderFunded,
        decimal CommissionBase, decimal GrossCommission,
        decimal PastilProductDiscount, decimal ProviderProductDiscount,
        decimal PastilCouponDiscount, decimal ProviderCouponDiscount,
        decimal DeliveryDiscount, decimal CouponSitePercent);

    /// <summary>
    /// حساب سفارش به سه جزء مستقل تفکیک می‌شود: سهم فروشگاه، کمیسیون خالص پاستیل و هزینه پیک.
    /// تخفیف هر طرف فقط از سهم خودش کم می‌شود. دو قرارداد قدیمی Split و ForOrder(stores)
    /// صرفاً برای سازگاری نگه داشته شده‌اند؛ مسیر ثبت و تعدیل از ForOrder(order) استفاده می‌کند.
    /// </summary>
    public static class ProductOrderCommissionRules
    {
        /// <summary>جمع تخفیفِ سهم پاستیل آیتم‌های باقی‌مانده‌ی یک فروشگاهِ سفارش (حذف‌شده‌ها حساب نمی‌شوند).</summary>
        public static decimal PastilFunded(IEnumerable<ProductOrderItem> items) =>
            (items ?? Enumerable.Empty<ProductOrderItem>())
                .Where(item => !item.Deleted && item.Count > 0 && item.PastilDiscountUnit > 0)
                .Sum(item => (decimal)item.PastilDiscountUnit * item.Count);

        public static (decimal Store, decimal Site) Split(decimal payment, decimal pastilFunded, decimal commissionPercent, decimal deliveryPrice = 0m)
        {
            var baseAmount = payment - deliveryPrice + pastilFunded;
            var store = baseAmount * (100m - commissionPercent) / 100m;
            return (store, payment - store);
        }

        /// <summary>
        /// سهم‌های کل سفارش. فروشگاهِ بدون Store (null)، پرداخت صفر و بدون تخفیف پاستیل، یا کمیسیونِ خارج از ۰..۱۰۰ نادیده گرفته می‌شود (مثل رفتار قبلی).
        /// </summary>
        public static (decimal Store, decimal Site, decimal PastilFunded) ForOrder(IEnumerable<ProductOrderStore> stores)
        {
            decimal totalStore = 0m, totalSite = 0m, totalFunded = 0m;
            foreach (var store in stores ?? Enumerable.Empty<ProductOrderStore>())
            {
                if (store.Deleted || store.Store == null)
                    continue;
                var percent = store.Store.CommissionPercent;
                if (percent < 0 || percent > 100)
                    continue;
                var funded = PastilFunded(store.ProductOrderItems);
                var payment = (decimal)store.PaymentPrice;
                if (payment <= 0 && funded <= 0)
                    continue;
                var (storeShare, siteShare) = Split(payment, funded, percent, (decimal)store.DeliveryPrice);
                totalStore += storeShare;
                totalSite += siteShare;
                totalFunded += funded;
            }
            return (totalStore, totalSite, totalFunded);
        }

        /// <summary>
        /// New funding policy: commission is based on the captured catalogue gross before either
        /// party's discount; each discount is deducted only from its sponsor. Delivery is a separate
        /// courier obligation. Keep the legacy overload above for historical calculation contracts.
        /// </summary>
        public static ProductOrderCommissionBreakdown ForOrder(ProductOrder order)
        {
            if (order == null) throw new ArgumentNullException(nameof(order));
            var stores = (order.ProductOrderStores ?? Array.Empty<ProductOrderStore>())
                .Where(s => !s.Deleted).ToList();
            decimal gross = 0m, goods = 0m, delivery = 0m, grossCommission = 0m, itemFunded = 0m;
            var aggregateRows = new List<(decimal Gross, decimal Goods, decimal Percent, bool MissingBase)>();

            foreach (var store in stores)
            {
                if (store.Store == null)
                    throw Invalid("اطلاعات کمیسیون فروشگاه کامل نیست.");
                var percent = store.CommissionPercent ?? store.Store.CommissionPercent;
                if (percent < 0m || percent > 100m)
                    throw Invalid("درصد کمیسیون فروشگاه معتبر نیست.");
                delivery += Nonnegative(store.DeliveryPrice);
                var items = (store.ProductOrderItems ?? Array.Empty<ProductOrderItem>())
                    .Where(i => !i.Deleted && i.Count > 0).ToList();
                if (items.Count == 0)
                {
                    // Some callers have only order-store snapshots. Never consult today's product price.
                    var rowGoods = store.Price > 0 ? Nonnegative(store.Price)
                        : Nonnegative(store.PaymentPrice) - Nonnegative(store.DeliveryPrice);
                    if (rowGoods < 0m) throw Invalid("مبلغ کالای فروشگاه معتبر نیست.");
                    var rowGross = store.BasePrice > 0 ? Nonnegative(store.BasePrice) : rowGoods;
                    aggregateRows.Add((rowGross, rowGoods, percent, store.BasePrice <= 0));
                    continue;
                }

                decimal rowItemGross = 0m, rowItemGoods = 0m, rowItemFunded = 0m;
                foreach (var item in items)
                {
                    var price = Nonnegative(item.Price);
                    var funded = Nonnegative(item.PastilDiscountUnit);
                    var basePrice = item.BasePrice > 0 ? Nonnegative(item.BasePrice) : price + funded;
                    if (basePrice < price || funded > basePrice - price)
                        throw Invalid("تخفیف ثبت‌شده کالا با قیمت سفارش سازگار نیست.");
                    rowItemGross += basePrice * item.Count;
                    rowItemGoods += price * item.Count;
                    rowItemFunded += funded * item.Count;
                }
                gross += rowItemGross;
                goods += rowItemGoods;
                itemFunded += rowItemFunded;
                grossCommission += Math.Round(rowItemGross * percent / 100m, 2, MidpointRounding.AwayFromZero);
            }

            // Retain the captured product subsidy when item details were not loaded. A missing
            // catalogue base in several stores cannot be allocated safely at different commission rates.
            var aggregateFunded = aggregateRows.Count > 0
                ? Math.Max(0m, Nonnegative(order.PastilFundedAmount) - itemFunded) : 0m;
            var missingBases = aggregateRows.Count(r => r.MissingBase);
            if (aggregateFunded > 0m && missingBases > 0 && aggregateRows.Count > 1)
                throw Invalid("برای محاسبه دقیق سهم‌ها، ریز کالاهای همه فروشگاه‌ها لازم است.");
            foreach (var row in aggregateRows)
            {
                var rowGross = row.Gross + (row.MissingBase ? aggregateFunded : 0m);
                gross += rowGross;
                goods += row.Goods;
                grossCommission += Math.Round(rowGross * row.Percent / 100m, 2, MidpointRounding.AwayFromZero);
            }
            var pastilProduct = itemFunded + aggregateFunded;
            var providerProduct = gross - goods - pastilProduct;
            if (providerProduct < 0m)
                throw Invalid("جمع تخفیف‌های تأمین‌شده با مبلغ کالا سازگار نیست.");

            var coupon = Nonnegative(order.RebatePrice);
            if (coupon > 0m && !order.RebateSiteFundedPercent.HasValue && order.RebateId.HasValue && order.Rebate == null)
                throw Invalid("اطلاعات تأمین‌کننده کد تخفیف برای محاسبه سهم‌ها لازم است.");
            var rebate = order.Rebate;
            var providerCoupon = rebate?.TargetType == ClubRewardTargetTypeEnum.Store;
            var sitePercent = order.RebateSiteFundedPercent ?? rebate?.SiteFundedPercent ?? (providerCoupon ? 0m : 100m);
            var providerPercent = order.RebateSiteFundedPercent.HasValue ? 100m - order.RebateSiteFundedPercent : rebate?.ProviderFundedPercent;
            if (sitePercent < 0m || sitePercent > 100m ||
                (!order.RebateSiteFundedPercent.HasValue && (rebate?.SiteFundedPercent.HasValue ?? false) != providerPercent.HasValue) ||
                (providerPercent.HasValue && (providerPercent.Value < 0m || providerPercent.Value > 100m || sitePercent + providerPercent.Value != 100m)))
                throw Invalid("درصد تأمین تخفیف پاستیل و فروشگاه معتبر نیست.");
            var siteCoupon = Math.Min(coupon, Math.Round(coupon * sitePercent / 100m, 0, MidpointRounding.AwayFromZero));
            var storeCoupon = coupon - siteCoupon;
            var deliveryDiscount = Nonnegative(order.ClubDeliveryDiscount) + Nonnegative(order.PastilDeliveryDiscount);
            if (deliveryDiscount > delivery)
                throw Invalid("تخفیف ارسال از هزینه ثبت‌شده ارسال بیشتر است.");

            var storeShare = gross - grossCommission - providerProduct - storeCoupon;
            var sitePure = grossCommission - pastilProduct - siteCoupon - deliveryDiscount;
            if (Math.Abs(storeShare + sitePure + delivery - Nonnegative(order.PaymentPrice)) > 0.01m)
                throw Invalid("جمع سهم فروشگاه، کمیسیون خالص و هزینه ارسال با مبلغ پرداخت‌شده سازگار نیست؛ ریز حساب بررسی شود.");
            return new ProductOrderCommissionBreakdown(storeShare, sitePure, delivery,
                pastilProduct + siteCoupon + deliveryDiscount, providerProduct + storeCoupon,
                gross, grossCommission, pastilProduct, providerProduct, siteCoupon, storeCoupon, deliveryDiscount, sitePercent);
        }

        private static decimal Nonnegative(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
                throw Invalid("مبلغ ثبت‌شده سفارش معتبر نیست.");
            return (decimal)value;
        }

        private static InvalidOperationException Invalid(string message) => new(message);
    }
}
