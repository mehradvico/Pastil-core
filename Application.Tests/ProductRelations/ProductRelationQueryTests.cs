using Application.Common.Enumerable;
using Application.Services.ProductSrvs.ProductSrv;
using Entities.Entities;
using Xunit;

namespace Application.Tests.ProductRelations;

public class ProductRelationQueryTests
{
    private static ProductOrderStore Store(string id, bool paid = true, bool canceled = false, bool deletedOrder = false, bool deletedStore = false) =>
        new()
        {
            ProductOrderId = id,
            Deleted = deletedStore,
            ProductOrder = new ProductOrder
            {
                Id = id, IsPaid = paid, Deleted = deletedOrder,
                ProductOrderState = new Code { Label = canceled ? nameof(ProductOrderStateEnum.ProductOrderState_Canceled) : "paid" }
            }
        };

    private static ProductOrderItem Item(ProductOrderStore store, long productId, bool deleted = false) =>
        new() { ProductOrderStore = store, ProductItem = new ProductItem { ProductId = productId }, Count = 3, Deleted = deleted };

    [Fact]
    public void Co_purchase_counts_each_eligible_order_once_per_companion_product()
    {
        var first = Store("a");
        var second = Store("b");
        var items = new List<ProductOrderItem> {
            Item(first, 1), Item(first, 2), Item(first, 3), Item(Store("a"), 3), Item(first, 4),
            Item(second, 2), Item(second, 3), Item(second, 4, deleted: true), Item(Store("b", deletedStore: true), 4)
        };
        foreach (var store in new[] { Store("c", paid: false), Store("d", canceled: true),
            Store("e", deletedOrder: true), Store("f", deletedStore: true) })
        {
            items.Add(Item(store, 1));
            items.Add(Item(store, 4));
        }
        items.Add(Item(Store("g"), 1, deleted: true));
        items.Add(Item(Store("g"), 4));
        items.Add(Item(Store("h"), 4));

        var counts = ProductRelationQueries.CoPurchaseCounts(items.AsQueryable(), [1, 2]).ToDictionary(r => r.ProductId, r => r.OrderCount);
        Assert.Equal(2, counts.Count);
        Assert.Equal(2, counts[3]);
        Assert.Equal(1, counts[4]);
    }

    [Fact]
    public void Order_limit_applies_to_distinct_orders_even_when_source_lines_repeat()
    {
        var items = Enumerable.Range(1, 3001).SelectMany(n =>
        {
            var store = Store(n.ToString());
            return new[] { Item(store, 1), Item(store, 1), Item(store, 2) };
        }).ToList();
        var companion = ProductRelationQueries.CoPurchaseCounts(items.AsQueryable(), [1]).Single();
        Assert.Equal(2L, companion.ProductId);
        Assert.Equal(3000, companion.OrderCount);
    }

    [Fact]
    public void Current_catalog_rows_control_visibility_price_and_stock_for_cached_ids()
    {
        long[] ranks = [1, 2, 3, 4, 5, 6, 7];
        var catalog = ranks.Select(id => new Product { Id = id, CategoryId = 10, Active = true, Price = 100,
            StatusId = ProductRelationEngine.AvailableStatusId }).ToList();
        var visible = ProductRelationQueries.VisibleProducts(catalog.AsQueryable());
        Assert.Equal(ranks, ProductRelationQueries.InRankOrder(ranks, visible.ToList(), ProductRelationKind.BoughtTogether).Select(p => p.Id));

        catalog[0].StatusId = (long)ProductStatusEnum.ProductStatus_NotAvailable;
        catalog[1].Price = 190;
        catalog[2].Active = false;
        catalog[3].Deleted = true;
        catalog[4].StatusId = (long)ProductStatusEnum.ProductStatus_Draft;
        catalog[5].Price = 0;
        var current = visible.OrderByDescending(p => p.Id).ToList();
        var similar = ProductRelationQueries.InRankOrder(ranks, current, ProductRelationKind.Similar);
        Assert.Equal(new long[] { 2, 7, 1, 6 }, similar.Select(p => p.Id));
        Assert.Equal(190L, similar[0].Price);
        var together = ProductRelationQueries.InRankOrder(ranks, current, ProductRelationKind.BoughtTogether);
        Assert.Equal(new long[] { 2, 7 }, together.Select(p => p.Id));
    }

    [Fact]
    public void Curated_ids_respect_admin_order_skip_duplicates_and_only_count_available_products_towards_take()
    {
        long[] relatedIds = [10, 2, 3, 2, 4, 5];
        var links = relatedIds.Select((id, i) => new ProductRelate { Id = i + 1, ProductId = 10, RelatedProductId = id })
            .Reverse().AsQueryable();
        var products = relatedIds.Distinct().Select(id => new Product { Id = id, Active = true, CategoryId = 1,
            Price = id == 3 ? 0 : 100, StatusId = ProductRelationEngine.AvailableStatusId }).AsQueryable();
        var ids = ProductRelationQueries.CuratedIds(links, ProductRelationQueries.VisibleProducts(products), 10, 2);
        Assert.Equal(new long[] { 2, 4 }, ids.ToList());
    }
}
