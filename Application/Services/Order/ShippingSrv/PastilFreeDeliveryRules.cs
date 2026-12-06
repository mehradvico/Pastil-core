using Entities.Entities.ShippingField;
using System;

namespace Application.Services.Order.ShippingSrv
{
    /// <summary>Customer subsidy in tomans; never changes the provider quote or actual carrier cost.</summary>
    public static class PastilFreeDeliveryRules
    {
        public const double MinimumGoodsAmount = 3_000_000;

        public static bool Qualifies(double goodsPrice, double rebatePrice, ShippingProviderEnum? provider) =>
            double.IsFinite(goodsPrice) && double.IsFinite(rebatePrice) &&
            goodsPrice >= 0 && rebatePrice >= 0 &&
            provider == ShippingProviderEnum.Miare && goodsPrice - rebatePrice >= MinimumGoodsAmount;

        public static double Discount(double goodsPrice, double rebatePrice, ShippingProviderEnum? provider,
            ShippingPaymentModeEnum? paymentMode, double deliveryPrice) =>
            Qualifies(goodsPrice, rebatePrice, provider) && paymentMode == ShippingPaymentModeEnum.Prepaid &&
            double.IsFinite(deliveryPrice) && deliveryPrice > 0 ? deliveryPrice : 0;

        public static double Payable(double deliveryPrice, double discount) => Math.Max(0, deliveryPrice - discount);
    }
}
