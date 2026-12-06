using System.Collections.Generic;
using System.Linq;

namespace Application.Services.FinanceSrvs.FinanceReportSrv
{
    // قواعد محض گزارش مالی کل پاستیل: پول واردشده از هر منبع، مانده‌ی بازگشتی و سهم‌ها.
    public static class FinanceReportRules
    {
        // کلید منابع درآمد؛ همان نام PaymentCallbackTypeEnum
        public static readonly string[] SourceKeys =
        {
            "ProductOrder", "PansionReserve", "SchoolReserve", "GroomerReserve", "ClinicReserve", "CoachReserve",
            "ConsultationPurchase", "Trip", "Cargo", "PastilAI"
        };

        public static string NormalizeSource(string callBackTypeLabel)
            => callBackTypeLabel;

        // مبلغی که کاربر برای این منبع پرداخت کرده: درگاه + برداشت از کیف پول
        public static double Received(double gatewayPaid, double walletSpent) => gatewayPaid + walletSpent;

        // درآمد خالص = دریافتی منهای مبالغی که به کیف پول کاربر برگشته است
        public static double Net(double received, double refunded) => received - refunded;

        // سهم شریک (کلینیک/فروشگاه/راننده) = دریافتی - سهم سایت؛ هیچ‌وقت منفی نمی‌شود
        public static double PartnerShare(double received, double siteShare) => System.Math.Max(0, received - siteShare);

        // رزرو تکمیل‌شده ممکن است در محل نقد شده باشد؛ کمیسیون کل خدمت از پول آنلاین بیشتر شود.
        public static double ProviderReserveSettlement(double onlineReceived, double finalSiteCommission) =>
            onlineReceived - finalSiteCommission;

        public class SourceRow
        {
            public string Source { get; set; }
            public int PaymentCount { get; set; }
            public double GatewayPaid { get; set; }
            public double WalletSpent { get; set; }
            public double Received { get; set; }
            public double SiteShare { get; set; }
            public double DeliveryPrice { get; set; }
            public double DeliveryDiscount { get; set; }
            public double PastilDeliveryDiscount { get; set; }
            public double PastilDeliveryCost { get; set; }
            public double CourierCostAdjustment { get; set; }
            public int PendingPastilDeliveryCostCount { get; set; }
            public double PayableDeliveryPrice => System.Math.Max(0, DeliveryPrice - DeliveryDiscount);
            public double SiteShareAfterCourierCost => SiteShare - CourierCostAdjustment;
            public double PartnerShare { get; set; }
        }

        public class Summary
        {
            public List<SourceRow> Sources { get; set; } = new();
            public double TotalGatewayPaid { get; set; }
            public double TotalWalletSpent { get; set; }
            public double TotalReceived { get; set; }
            // مبلغ برگشت‌داده‌شده به کیف پول (اعتبارهای بدون پرداخت درگاهی: بازپرداخت/تعدیل)
            public double RefundedToWallet { get; set; }
            public double NetRevenue { get; set; }
            public double TotalSiteShare { get; set; }
            public double TotalDeliveryPrice { get; set; }
            public double TotalDeliveryDiscount => Sources.Sum(x => x.DeliveryDiscount);
            public double TotalPayableDeliveryPrice => Sources.Sum(x => x.PayableDeliveryPrice);
            public double TotalPastilDeliveryDiscount => Sources.Sum(x => x.PastilDeliveryDiscount);
            public double CancelledPastilDeliveryCost { get; set; }
            public double TotalPastilDeliveryCost => Sources.Sum(x => x.PastilDeliveryCost) + CancelledPastilDeliveryCost;
            public int PendingPastilDeliveryCostCount => Sources.Sum(x => x.PendingPastilDeliveryCostCount);
            public double TotalSiteShareAfterCourierCost => Sources.Sum(x => x.SiteShareAfterCourierCost) - CancelledPastilDeliveryCost;
            public double TotalPartnerShare { get; set; }
            // شارژ کیف پول از درگاه: درآمد نیست (بدهی سایت به کاربر) و جدا نمایش داده می‌شود
            public double WalletTopUps { get; set; }
        }

        public static Summary Build(IEnumerable<SourceRow> rows, double refundedToWallet, double walletTopUps, double cancelledCourierCost = 0)
        {
            var list = (rows ?? Enumerable.Empty<SourceRow>()).ToList();
            var summary = new Summary { Sources = list, RefundedToWallet = refundedToWallet, WalletTopUps = walletTopUps };
            summary.CancelledPastilDeliveryCost = cancelledCourierCost;
            summary.TotalGatewayPaid = list.Sum(x => x.GatewayPaid);
            summary.TotalWalletSpent = list.Sum(x => x.WalletSpent);
            summary.TotalReceived = list.Sum(x => x.Received);
            summary.TotalSiteShare = list.Sum(x => x.SiteShare);
            summary.TotalDeliveryPrice = list.Sum(x => x.DeliveryPrice);
            summary.TotalPartnerShare = list.Sum(x => x.PartnerShare);
            summary.NetRevenue = Net(summary.TotalReceived, refundedToWallet);
            return summary;
        }
    }
}
