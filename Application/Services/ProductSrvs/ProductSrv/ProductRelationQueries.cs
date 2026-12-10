using Application.Common.Enumerable;
using Entities.Entities;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.ProductSrvs.ProductSrv
{
    public static class ProductRelationQueries
    {
        private const int CoPurchaseOrderLimit = 3000;
        public sealed record CoPurchaseCount(long ProductId, int OrderCount);

        public static IQueryable<CoPurchaseCount> CoPurchaseCounts(IQueryable<ProductOrderItem> items, List<long> productIds)
        {
            var canceled = ProductOrderStateEnum.ProductOrderState_Canceled.ToString();
            var orderIds = items
                .Where(i => !i.Deleted && productIds.Contains(i.ProductItem.ProductId)
                    && !i.ProductOrderStore.Deleted && !i.ProductOrderStore.ProductOrder.Deleted
                    && i.ProductOrderStore.ProductOrder.IsPaid && i.ProductOrderStore.ProductOrder.ProductOrderState.Label != canceled)
                .Select(i => i.ProductOrderStore.ProductOrderId).Distinct().Take(CoPurchaseOrderLimit);

            var pairs = from item in items
                        join orderId in orderIds on item.ProductOrderStore.ProductOrderId equals orderId
                        where !item.Deleted && !item.ProductOrderStore.Deleted && !productIds.Contains(item.ProductItem.ProductId)
                        select new { item.ProductItem.ProductId, OrderId = orderId };

            return pairs.Distinct().GroupBy(pair => pair.ProductId)
                .Select(g => new CoPurchaseCount(g.Key, g.Count()));
        }

        private static IQueryable<Product> PublishedProducts(IQueryable<Product> products) =>
            products.Where(p => !p.Deleted && p.Active && p.StatusId != (long)ProductStatusEnum.ProductStatus_Draft);

        public static IQueryable<Product> VisibleProducts(IQueryable<Product> products) =>
            PublishedProducts(products).Where(p => p.CategoryId != null);

        public static IQueryable<Product> Source(IQueryable<Product> products, long id, ProductRelationKind kind) =>
            (kind == ProductRelationKind.Similar ? VisibleProducts(products) : PublishedProducts(products)).Where(p => p.Id == id);

        public static IQueryable<long> CuratedIds(IQueryable<ProductRelate> relations, IQueryable<Product> visibleProducts,
            long productId, int take)
        {
            var availableIds = visibleProducts.Where(p => p.StatusId == ProductRelationEngine.AvailableStatusId && p.Price > 0)
                .Select(p => p.Id);
            return relations.Where(r => r.ProductId == productId && r.RelatedProductId != productId && availableIds.Contains(r.RelatedProductId))
                .GroupBy(r => r.RelatedProductId).OrderBy(g => g.Min(r => r.Id)).Select(g => g.Key).Take(take);
        }

        public static List<Product> InRankOrder(IReadOnlyList<long> ids, List<Product> currentProducts, ProductRelationKind? kind)
        {
            var byId = currentProducts.ToDictionary(p => p.Id);
            var ranked = ids.Where(byId.ContainsKey).Select(id => byId[id]);
            bool Available(Product p) => p.StatusId == ProductRelationEngine.AvailableStatusId && p.Price > 0;
            return kind switch
            {
                ProductRelationKind.BoughtTogether => ranked.Where(Available).ToList(),
                ProductRelationKind.Similar => ranked.OrderByDescending(Available).ToList(),
                _ => ranked.ToList()
            };
        }
    }
}
