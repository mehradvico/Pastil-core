using Application.Services.FinanceSrvs.FinanceReportSrv;
using Application.Services.Order.PaymentSrv;
using Application.Services.Order.ProductOrderSrv;
using Application.Services.Order.ShippingSrv;
using Entities.Entities;
using Entities.Entities.ShippingField;
using Xunit;

namespace Application.Tests;

public class PastilFreeDeliveryTests
{
    [Theory]
    [InlineData(2_999_999, 0, false)]
    [InlineData(3_000_000, 0, true)]
    [InlineData(3_000_001, 0, true)]
    [InlineData(3_199_999, 200_000, false)]
    [InlineData(3_200_000, 200_000, true)]
    [InlineData(3_200_001, 200_000, true)]
    public void Threshold_uses_goods_after_coupon_excluding_shipping(double goods, double coupon, bool free)
        => Assert.Equal(free ? 180_000d : 0d, PastilFreeDeliveryRules.Discount(goods, coupon,
            ShippingProviderEnum.Miare, ShippingPaymentModeEnum.Prepaid, 180_000));

    [Theory]
    [InlineData(ShippingProviderEnum.Tipax)]
    [InlineData(ShippingProviderEnum.AloPeyk)]
    [InlineData(ShippingProviderEnum.None)]
    public void Other_delivery_methods_keep_their_customer_charge(ShippingProviderEnum provider)
        => Assert.Equal(0, PastilFreeDeliveryRules.Discount(4_000_000, 0, provider, ShippingPaymentModeEnum.Prepaid, 180_000));

    [Fact]
    public void Receiver_pays_is_never_presented_as_a_sponsored_prepaid_trip()
        => Assert.Equal(0, PastilFreeDeliveryRules.Discount(4_000_000, 0,
            ShippingProviderEnum.Miare, ShippingPaymentModeEnum.ReceiverPays, 180_000));

    [Theory]
    [InlineData(180_000)]
    [InlineData(280_000)] // express includes the surcharge
    public void Full_quote_is_sponsored_including_express(double quote)
        => Assert.Equal(0, PastilFreeDeliveryRules.Payable(quote, PastilFreeDeliveryRules.Discount(
            4_000_000, 250_000, ShippingProviderEnum.Miare, ShippingPaymentModeEnum.Prepaid, quote)));

    [Fact]
    public void Free_delivery_preserves_store_share_and_courier_obligation()
    {
        var order = Order();
        var paidDelivery = ProductOrderCommissionRules.ForOrder(order);
        order.PastilDeliveryDiscount = 180_000;
        order.ProductOrderStores.Single().DeliveryDiscount = 180_000;
        order.PaymentPrice -= 180_000;
        var free = ProductOrderCommissionRules.ForOrder(order);
        Assert.Equal(paidDelivery.Store, free.Store);
        Assert.Equal(paidDelivery.Delivery, free.Delivery);
        Assert.Equal(paidDelivery.SitePure - 180_000m, free.SitePure);
        Assert.Equal((decimal)order.PaymentPrice, free.Store + free.SitePure + free.Delivery);
        Assert.Equal(paidDelivery.PastilFunded + 180_000m, free.PastilFunded);
    }

    [Fact]
    public void Large_courier_cost_can_make_site_share_negative_without_charging_the_store()
    {
        var order = Order();
        order.DeliveryPrice = order.PastilDeliveryDiscount = 800_000;
        var store = order.ProductOrderStores.Single();
        store.DeliveryPrice = store.DeliveryDiscount = 800_000;
        store.PaymentPrice = 4_800_000;
        order.PaymentPrice = 3_750_000;
        var split = ProductOrderCommissionRules.ForOrder(order);
        Assert.Equal(3_600_000m, split.Store);
        Assert.Equal(-650_000m, split.SitePure);
        Assert.Equal((decimal)order.PaymentPrice, split.Store + split.SitePure + split.Delivery);
    }

    [Fact]
    public void Wallet_and_gateway_only_cover_the_discounted_total()
    {
        const double payable = 3_750_000;
        var wallet = PaymentAmountHelper.GetWalletContribution(2_000_000, payable);
        var gateway = payable - wallet;
        Assert.Equal(1_750_000, gateway);
        Assert.Equal(payable, wallet + gateway);
        Assert.Equal(payable, PaymentAmountHelper.GetWalletContribution(5_000_000, payable));
    }

    [Fact]
    public void Reducing_paid_goods_below_threshold_keeps_free_delivery_and_refunds_only_paid_goods()
    {
        var changed = ProductOrderAdjustmentRules.RecalculateOrder(
            4_000_000, 250_000, 3_750_000, 180_000, 180_000, 2_000_000, 2_000_000);
        Assert.Equal(1_875_000, changed.PaymentPrice);
        Assert.Equal(1_875_000, changed.Refund);
        Assert.Equal(3_750_000, changed.PaymentPrice + changed.Refund);
    }

    [Theory]
    [InlineData(0, 180_000, -30_000)] // quote retained until carrier reports final cost
    [InlineData(40_000, 220_000, -70_000)]
    [InlineData(-30_000, 150_000, 0)]
    public void Final_carrier_cost_changes_only_site_margin_not_customer_receipts(double adjustment, double cost, double margin)
    {
        var row = new FinanceReportRules.SourceRow { Source = "ProductOrder", Received = 3_750_000,
            SiteShare = -30_000, DeliveryPrice = 180_000, DeliveryDiscount = 180_000,
            PastilDeliveryDiscount = 180_000, PastilDeliveryCost = cost, CourierCostAdjustment = adjustment };
        var report = FinanceReportRules.Build(new[] { row }, 0, 0);
        Assert.Equal(0, row.PayableDeliveryPrice);
        Assert.Equal(margin, report.TotalSiteShareAfterCourierCost);
        Assert.Equal(3_750_000, report.TotalReceived);
        Assert.Equal(cost, report.TotalPastilDeliveryCost);
    }

    [Fact]
    public void Cancelled_order_keeps_real_courier_expense_without_recreating_customer_payment()
    {
        var summary = FinanceReportRules.Build(Array.Empty<FinanceReportRules.SourceRow>(), 3_750_000, 0, 220_000);
        Assert.Equal(0, summary.TotalReceived);
        Assert.Equal(220_000, summary.TotalPastilDeliveryCost);
        Assert.Equal(-220_000, summary.TotalSiteShareAfterCourierCost);
        Assert.Equal(3_750_000, summary.RefundedToWallet);
    }

    private static ProductOrder Order() => new()
    {
        Price = 4_000_000, BasePrice = 4_000_000, RebatePrice = 250_000,
        RebateSiteFundedPercent = 100, PaymentPrice = 3_930_000, DeliveryPrice = 180_000,
        ProductOrderStores = new List<ProductOrderStore> { new() {
            Price = 4_000_000, BasePrice = 4_000_000, PaymentPrice = 4_180_000, DeliveryPrice = 180_000,
            Store = new Store { CommissionPercent = 10 },
            ShippingProvider = ShippingProviderEnum.Miare, ShippingPaymentMode = ShippingPaymentModeEnum.Prepaid,
            ProductOrderItems = new List<ProductOrderItem> { new() { Count = 1, Price = 4_000_000, BasePrice = 4_000_000 } }
        } }
    };
}
