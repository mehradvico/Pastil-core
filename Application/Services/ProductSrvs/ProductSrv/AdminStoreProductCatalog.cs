using Application.Common.Enumerable;
using Application.Services.ProductSrv.Dto;
using Application.Services.ProductSrvs.ProductSrv.Dto;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System.Linq;

namespace Application.Services.ProductSrvs.ProductSrv
{
    internal static class AdminStoreProductCatalog
    {
        internal sealed class State
        {
            public long Id { get; set; }
            public bool HasPicture { get; set; }
            public bool IsAvailable { get; set; }
            public bool HasPrice { get; set; }
            public bool HasStock { get; set; }
        }

        internal static bool Enabled(ProductInputDto dto) =>
            dto.IsAdmin && dto.StoreId.HasValue && dto.IncludeStoreFilterCounts;

        internal static IQueryable<State> States(IQueryable<Product> products, long storeId) =>
            products.Select(p => new State
            {
                Id = p.Id,
                HasPicture = p.PictureId.HasValue,
                HasPrice = p.ProductItems.Any(i => i.StoreId == storeId && !i.Deleted && i.BasePrice > 0 && i.Price > 0),
                HasStock = p.ProductItems.Any(i => i.StoreId == storeId && !i.Deleted && i.Quantity > 0),
                IsAvailable = p.Active && !p.Deleted && p.StatusId == (long)ProductStatusEnum.ProductStatus_Available &&
                    p.ProductItems.Any(i => i.StoreId == storeId && !i.Deleted && i.Active && i.SystemActive &&
                        i.Quantity > 0 && i.BasePrice > 0 && i.Price > 0 && i.Store.Active && !i.Store.Deleted)
            });

        internal static IQueryable<State> Filter(IQueryable<State> states, ProductInputDto dto)
        {
            if (dto.HasPicture.HasValue) states = states.Where(s => s.HasPicture == dto.HasPicture.Value);
            if (dto.StoreAvailable.HasValue) states = states.Where(s => s.IsAvailable == dto.StoreAvailable.Value);
            if (dto.StoreHasPrice.HasValue) states = states.Where(s => s.HasPrice == dto.StoreHasPrice.Value);
            if (dto.StoreHasStock.HasValue) states = states.Where(s => s.HasStock == dto.StoreHasStock.Value);
            return states;
        }

        internal static StoreProductFilterCountsDto Counts(IQueryable<State> states, ProductInputDto dto)
        {
            // At most sixteen groups; never fetch the complete store catalog to filter in the panel.
            var groups = states.GroupBy(s => new { s.HasPicture, s.IsAvailable, s.HasPrice, s.HasStock })
                .Select(g => new { g.Key.HasPicture, g.Key.IsAvailable, g.Key.HasPrice, g.Key.HasStock, Count = g.Count() })
                .ToList();
            StoreProductFilterCountDto Count(string dimension)
            {
                var eligible = groups.Where(g =>
                    (dimension == "picture" || !dto.HasPicture.HasValue || g.HasPicture == dto.HasPicture.Value) &&
                    (dimension == "available" || !dto.StoreAvailable.HasValue || g.IsAvailable == dto.StoreAvailable.Value) &&
                    (dimension == "price" || !dto.StoreHasPrice.HasValue || g.HasPrice == dto.StoreHasPrice.Value) &&
                    (dimension == "stock" || !dto.StoreHasStock.HasValue || g.HasStock == dto.StoreHasStock.Value)).ToList();
                var yes = eligible.Where(g => dimension switch
                {
                    "picture" => g.HasPicture,
                    "available" => g.IsAvailable,
                    "price" => g.HasPrice,
                    _ => g.HasStock
                }).Sum(g => g.Count);
                var all = eligible.Sum(g => g.Count);
                return new StoreProductFilterCountDto { All = all, Yes = yes, No = all - yes };
            }
            return new StoreProductFilterCountsDto
            {
                Picture = Count("picture"), Available = Count("available"), Price = Count("price"), Stock = Count("stock")
            };
        }

        internal static void FillOffers(IDataBaseContext context, ProductSearchDto result, long storeId)
        {
            var ids = result.List.Select(p => p.Id).ToList();
            if (ids.Count == 0) return;
            var items = context.ProductItems.AsNoTracking()
                .Where(i => i.StoreId == storeId && !i.Deleted && ids.Contains(i.ProductId))
                .Select(i => new { i.Id, i.ProductId, i.Price, i.BasePrice, i.Quantity, i.Active, i.SystemActive })
                .ToList().ToLookup(i => i.ProductId);
            foreach (var product in result.List)
            {
                var offers = items[product.Id].ToList();
                var best = offers.Where(i => i.Price > 0 && i.BasePrice > 0)
                    .OrderByDescending(i => i.Active && i.SystemActive && i.Quantity > 0)
                    .ThenBy(i => i.Price).ThenBy(i => i.Id).FirstOrDefault();
                product.StoreOffer = new StoreProductOfferSummaryDto
                {
                    IsAvailable = product.Active && product.StatusId == (long)ProductStatusEnum.ProductStatus_Available &&
                        product.Availability?.IsAvailable == true,
                    HasPrice = offers.Any(i => i.Price > 0 && i.BasePrice > 0),
                    HasStock = offers.Any(i => i.Quantity > 0),
                    Price = best?.Price ?? 0,
                    BasePrice = best?.BasePrice ?? 0,
                    Quantity = offers.Sum(i => (long)System.Math.Max(0, i.Quantity))
                };
            }
        }
    }
}
