using Entities.Entities.ShippingField;
using Application.Common.Enumerable;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.FinanceReportSrv
{
    public sealed class PastilDeliveryCosts
    {
        // ProviderCost is stored in rials; all values in this projection are tomans.
        public double CostAdjustment { get; set; }
        public double Cost { get; set; }
        public int PendingCount { get; set; }
    }

    public static class PastilDeliveryFinance
    {
        internal sealed class StoreCost
        {
            public string OrderId { get; set; }
            public double CostAdjustment { get; set; }
            public double Cost { get; set; }
            public bool Pending { get; set; }
        }

        internal static IQueryable<StoreCost> QueryStoreCosts(IDataBaseContext db) =>
            db.ProductOrderStores.AsNoTracking()
                .Where(s => !s.Deleted && s.ProductOrder.PastilDeliveryDiscount > 0 &&
                    s.DeliveryDiscount > 0 && s.ShippingProvider == ShippingProviderEnum.Miare)
                .Select(s => new StoreCost
                {
                    OrderId = s.ProductOrderId,
                    CostAdjustment = s.Shipment != null && s.Shipment.ProviderCost.HasValue
                        ? s.Shipment.ProviderCost.Value / 10d - s.DeliveryPrice : 0,
                    Cost = s.Shipment != null && s.Shipment.ProviderCost.HasValue
                        ? s.Shipment.ProviderCost.Value / 10d : s.DeliveryPrice,
                    Pending = s.Shipment == null || !s.Shipment.ProviderCost.HasValue,
                });

        public static async Task<double> CancelledCostAsync(IDataBaseContext db, System.DateTime? from, System.DateTime? to,
            CancellationToken ct = default)
        {
            var query = db.Shipments.AsNoTracking().Where(s => s.Provider == ShippingProviderEnum.Miare && s.ProviderCost > 0 &&
                s.ProductOrderStore.DeliveryDiscount > 0 && s.ProductOrderStore.ProductOrder.PastilDeliveryDiscount > 0 && s.ProductOrderStore.ProductOrder.IsPaid &&
                (s.ProductOrderStore.ProductOrder.Deleted || s.ProductOrderStore.ProductOrder.ProductOrderStateId == (long)ProductOrderStateEnum.ProductOrderState_Canceled));
            if (from.HasValue) query = query.Where(s => (s.ProductOrderStore.ProductOrder.CancelledDate ?? s.ProductOrderStore.ProductOrder.CreateDate) >= from.Value);
            if (to.HasValue) query = query.Where(s => (s.ProductOrderStore.ProductOrder.CancelledDate ?? s.ProductOrderStore.ProductOrder.CreateDate) < to.Value);
            return await query.SumAsync(s => s.ProviderCost / 10d, ct) ?? 0;
        }

        public static async Task<PastilDeliveryCosts> ReadAsync(IDataBaseContext db, IQueryable<string> orderIds,
            CancellationToken ct = default) => await QueryStoreCosts(db)
            .Where(s => orderIds.Contains(s.OrderId))
            .GroupBy(s => 1).Select(g => new PastilDeliveryCosts
            {
                CostAdjustment = g.Sum(s => s.CostAdjustment),
                Cost = g.Sum(s => s.Cost),
                PendingCount = g.Count(s => s.Pending)
            }).SingleOrDefaultAsync(ct) ?? new PastilDeliveryCosts();
    }
}
