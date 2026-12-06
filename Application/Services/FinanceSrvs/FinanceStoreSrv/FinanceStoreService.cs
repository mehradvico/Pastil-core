using Application.Common.Dto.Result;
using Application.Services.FinanceSrvs.FinanceStoreSrv.Dto;
using Application.Services.FinanceSrvs.FinanceStoreSrv.Iface;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.FinanceSrvs.FinanceStoreSrv
{
    public class FinanceStoreService : Iface.IFinanceStoreService
    {
        private readonly IDataBaseContext _context;

        public FinanceStoreService(IDataBaseContext context)
        {
            _context = context;
        }

        public BaseResultDto<FinanceStoreVDto> Search(FinanceStoreInputDto dto)
        {
            try
            {
                if (dto == null)
                    return new BaseResultDto<FinanceStoreVDto>(false, null);

                if (dto.StoreId <= 0)
                    return new BaseResultDto<FinanceStoreVDto>(false, null);

                var baseQ = Application.Services.FinanceSrvs.SettlementSrv.SettlementSources.StoreOrders(_context, new[] { dto.StoreId })
                    .AsNoTracking()
                    .Where(o => !o.Deleted && o.IsPaid)
                    .Where(o => o.ProductOrderStores.Any(s => s.StoreId == dto.StoreId && !s.Deleted))
                    .Include(o => o.User)
                    .Include(o => o.ProductOrderStatus)
                    .AsQueryable();

                if (dto.Permitted.HasValue)
                    baseQ = baseQ.Where(o => (o.Permitted || _context.SettlementStores.Any(l => l.ProductOrderId == o.Id)) == dto.Permitted.Value);

                if (dto.UserDelivery.HasValue)
                {
                    var sendLabel = Application.Common.Enumerable.ProductOrderStatusEnum.ProductOrderStatus_Send.ToString();
                    baseQ = dto.UserDelivery.Value switch
                    {
                        0 => baseQ.Where(o => o.IsPaid && o.UserReceived == null && o.ProductOrderStatus.Label == sendLabel),
                        1 => baseQ.Where(o => o.UserReceived == true),
                        2 => baseQ.Where(o => o.UserReceived == false),
                        _ => baseQ
                    };
                }

                var list = baseQ
                    .OrderByDescending(o => o.CreateDate)
                    .Select(o => new FinanceProductOrderVDto
                    {
                        CompletedAt = o.UserReceivedDate ?? o.CreateDate,
                        ProductOrderId = o.Id,
                        OrderCode = o.OrderCode,
                        BuyerFullName = o.User != null ? ((o.User.FirstName ?? "") + " " + (o.User.LastName ?? "")).Trim() : "",
                        PaymentPrice = o.PaymentPrice,
                        GoodsPrice = o.ProductOrderStores.Where(s => !s.Deleted).Sum(s => s.PaymentPrice - s.DeliveryPrice),
                        DeliveryPrice = o.ProductOrderStores.Where(s => !s.Deleted).Sum(s => s.DeliveryPrice),
                        DeliveryDiscount = o.ClubDeliveryDiscount + o.PastilDeliveryDiscount,
                        PastilDeliveryDiscount = o.PastilDeliveryDiscount,
                        CourierCostAdjustment = o.PastilDeliveryDiscount > 0 ? o.ProductOrderStores.Where(s => !s.Deleted && s.DeliveryDiscount > 0 &&
                            s.ShippingProvider == Entities.Entities.ShippingField.ShippingProviderEnum.Miare && s.Shipment != null && s.Shipment.ProviderCost.HasValue)
                            .Sum(s => s.Shipment.ProviderCost.Value / 10d - s.DeliveryPrice) : 0,
                        PendingPastilDeliveryCostCount = o.PastilDeliveryDiscount > 0 ? o.ProductOrderStores.Count(s => !s.Deleted && s.DeliveryDiscount > 0 &&
                            s.ShippingProvider == Entities.Entities.ShippingField.ShippingProviderEnum.Miare && (s.Shipment == null || !s.Shipment.ProviderCost.HasValue)) : 0,
                        CommissionBase = 0,
                        CommissionAmount = o.StoreShare != 0 || o.SiteShare != 0
                            ? o.ProductOrderStores.Where(s => !s.Deleted).Sum(s => s.PaymentPrice - s.DeliveryPrice) + o.PastilFundedAmount - o.StoreShare
                            : 0,
                        NetCommissionAmount = o.StoreShare != 0 || o.SiteShare != 0
                            ? o.SiteShare - o.ProductOrderStores.Where(s => !s.Deleted).Sum(s => s.DeliveryPrice)
                            : 0,
                        AccountingReviewRequired = o.ProductOrderStores.Count(s => !s.Deleted) != 1,

                        CommissionPercent = o.ProductOrderStores
                            .Where(s => s.StoreId == dto.StoreId && !s.Deleted)
                            .Select(s => (decimal?)s.Store.CommissionPercent)
                            .FirstOrDefault() ?? 0,

                        StoreShare = o.StoreShare,
                        SiteShare = o.SiteShare - o.ProductOrderStores.Where(s => !s.Deleted).Sum(s => s.DeliveryPrice),
                        PastilFundedAmount = o.PastilFundedAmount,
                        SiteFundedDiscount = o.SiteFundedDiscount,
                        ProviderFundedDiscount = o.ProviderFundedDiscount,
                        FundingSnapshotAvailable = o.SiteFundedDiscount.HasValue && o.ProviderFundedDiscount.HasValue,
                        StatusLabel = o.ProductOrderStatus != null ? o.ProductOrderStatus.Name : null,
                        Permitted = o.Permitted || _context.SettlementStores.Any(l => l.ProductOrderId == o.Id),
                        UserReceived = o.UserReceived,
                        UserReceivedDate = o.UserReceivedDate,
                        UserReceivedAuto = o.UserReceivedAuto,
                        UserReceiveNote = o.UserReceiveNote
                    })
                    .ToList();

                // Aggregate item snapshots separately: avoid nesting an aggregate over a subquery in SQL Server.
                var financeOrderIds = baseQ.Select(o => o.Id);
                var itemBases = _context.ProductOrderItems.AsNoTracking()
                    .Where(i => !i.Deleted && i.Count > 0 && !i.ProductOrderStore.Deleted
                        && financeOrderIds.Contains(i.ProductOrderStore.ProductOrderId))
                    .GroupBy(i => i.ProductOrderStoreId)
                    .Select(g => new { StoreId = g.Key, Gross = g.Sum(i => (i.BasePrice > 0 ? i.BasePrice : i.Price + i.PastilDiscountUnit) * i.Count) })
                    .ToDictionary(x => x.StoreId, x => x.Gross);
                var storeBases = _context.ProductOrderStores.AsNoTracking()
                    .Where(s => !s.Deleted && financeOrderIds.Contains(s.ProductOrderId))
                    .Select(s => new { s.Id, s.ProductOrderId, s.BasePrice, s.Price, s.PaymentPrice, s.DeliveryPrice })
                    .ToList().GroupBy(s => s.ProductOrderId).ToDictionary(g => g.Key, g => g.ToList());
                foreach (var row in list)
                {
                    row.CommissionBase = storeBases.TryGetValue(row.ProductOrderId, out var stores)
                        ? stores.Sum(s => itemBases.TryGetValue(s.Id, out var gross) ? gross
                            : s.BasePrice > 0 ? s.BasePrice : s.Price > 0 ? s.Price : s.PaymentPrice - s.DeliveryPrice)
                        : 0;
                    // Sponsorship comes from the immutable order snapshot, never today's coupon.
                    row.CommissionAmount = row.FundingSnapshotAvailable ? row.SiteShare + row.SiteFundedDiscount.Value : 0;
                    row.NetCommissionAmount = row.SiteShare;
                    row.CommissionPercent = row.FundingSnapshotAvailable && row.CommissionBase > 0
                        ? Math.Round((decimal)(row.CommissionAmount / row.CommissionBase * 100), 4) : 0;
                    row.AccountingReviewRequired = row.AccountingReviewRequired
                        || Math.Abs(row.PaymentPrice - row.StoreShare - row.SiteShare - row.DeliveryPrice) > 0.01;
                }

                var res = new FinanceStoreVDto
                {
                    StoreId = dto.StoreId,
                    ProductOrderCount = list.Count,
                    TotalStoreShare = list.Sum(x => x.StoreShare),
                    TotalSiteShare = list.Sum(x => x.SiteShare),
                    TotalGoodsPrice = list.Sum(x => x.GoodsPrice),
                    TotalDeliveryPrice = list.Sum(x => x.DeliveryPrice),
                    TotalCommissionAmount = list.Sum(x => x.CommissionAmount),
                    TotalNetCommissionAmount = list.Sum(x => x.NetCommissionAmount),
                    AccountingReviewRequiredCount = list.Count(x => x.AccountingReviewRequired),
                    TotalPastilFundedAmount = list.Sum(x => x.PastilFundedAmount),
                    TotalSiteFundedDiscount = list.All(x => x.FundingSnapshotAvailable) ? list.Sum(x => x.SiteFundedDiscount) : null,
                    TotalProviderFundedDiscount = list.All(x => x.FundingSnapshotAvailable) ? list.Sum(x => x.ProviderFundedDiscount) : null,
                    NotReceivedCount = list.Count(x => x.UserReceived == false),
                    ReceivedCount = list.Count(x => x.UserReceived == true),
                    FinanceProductOrders = list ?? new List<FinanceProductOrderVDto>()
                };

                return new BaseResultDto<FinanceStoreVDto>(true, res);
            }
            catch
            {
                return new BaseResultDto<FinanceStoreVDto>(false, null);
            }
        }
    }
}
