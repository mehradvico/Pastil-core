using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.FinanceStoreSrv.Dto
{
    public class FinanceStoreVDto
    {
        public long StoreId { get; set; }
        public int ProductOrderCount { get; set; }
        public double TotalStoreShare { get; set; }
        public double TotalSiteShare { get; set; }
        public double TotalGoodsPrice { get; set; }
        public double TotalDeliveryPrice { get; set; }
        public double TotalPayableDeliveryPrice => FinanceProductOrders?.Sum(o => o.PayableDeliveryPrice) ?? 0;
        public double TotalPastilDeliveryCost => FinanceProductOrders?.Sum(o => o.PastilDeliveryCost) ?? 0;
        public int PendingPastilDeliveryCostCount => FinanceProductOrders?.Sum(o => o.PendingPastilDeliveryCostCount) ?? 0;
        public double TotalSiteShareAfterCourierCost => FinanceProductOrders?.Sum(o => o.SiteShareAfterCourierCost) ?? 0;
        public double TotalCommissionAmount { get; set; }
        public double TotalNetCommissionAmount { get; set; }
        public int AccountingReviewRequiredCount { get; set; }
        public double TotalPastilFundedAmount { get; set; }
        public double? TotalSiteFundedDiscount { get; set; }
        public double? TotalProviderFundedDiscount { get; set; }
        // شمار سفارش‌هایی که مشتری «تحویل نگرفتم» زده (پیش از تسویه بررسی شوند) / «تحویل گرفتم» (یا تأیید خودکار) زده
        public int NotReceivedCount { get; set; }
        public int ReceivedCount { get; set; }
        public List<FinanceProductOrderVDto> FinanceProductOrders { get; set; }
    }
}
