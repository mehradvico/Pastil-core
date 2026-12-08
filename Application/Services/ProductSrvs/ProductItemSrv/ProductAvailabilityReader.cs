using Application.Common.Enumerable;
using Application.Services.ProductSrvs.ProductItemSrv.Dto;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.ProductSrvs.ProductItemSrv
{
    internal static class ProductAvailabilityReader
    {
        internal static Dictionary<long, ProductAvailabilityDto> Read(
            IDataBaseContext context, long storeId, IEnumerable<long> productIds)
        {
            var ids = productIds.Distinct().ToList();
            if (ids.Count == 0) return new();
            var products = context.Products.AsNoTracking().Where(p => ids.Contains(p.Id))
                .Select(p => new
                {
                    p.Id, p.Active, p.Deleted, p.StatusId,
                    HasImage = p.PictureId != null ||
                        context.ProductImageSuggestions.Any(s => s.ProductId == p.Id && s.StoreId == storeId &&
                            (s.Status == ProductImageSuggestionStatus.Pending || s.Status == ProductImageSuggestionStatus.Approved)) ||
                        context.MissingProducts.Any(m => m.ProductId == p.Id && m.StoreId == storeId &&
                            m.Status == MissingProductStatus.Approved && m.PictureId != null)
                }).ToList();
            var storeActive = context.Stores.Any(s => s.Id == storeId && s.Active && !s.Deleted);
            var rows = context.ProductItems.AsNoTracking()
                .Where(i => ids.Contains(i.ProductId) && i.StoreId == storeId && !i.Deleted)
                .Select(i => new { i.ProductId, i.BasePrice, i.Price, i.Quantity, i.Active, i.SystemActive })
                .ToList().ToLookup(i => i.ProductId);
            var result = new Dictionary<long, ProductAvailabilityDto>();
            foreach (var product in products)
            {
                var items = rows[product.Id].ToList();
                var value = new ProductAvailabilityDto { HasStoreImage = product.HasImage };
                void Add(string code, string message) => value.Reasons.Add(new() { Code = code, Message = message });
                if (!items.Any(i => i.Quantity > 0))
                    Add("missing_stock", "برای این محصول موجودی ثبت نکرده‌اید؛ محصول شما ناموجود نمایش داده می‌شود.");
                if (!items.Any(i => i.BasePrice > 0 && i.Price > 0))
                    Add("missing_price", "برای این محصول قیمت معتبر ثبت نکرده‌اید؛ محصول شما ناموجود نمایش داده می‌شود.");
                if (!storeActive)
                    Add("store_inactive", "فروشگاه شما فعال نیست؛ محصول شما ناموجود نمایش داده می‌شود.");
                if (!product.Active || product.Deleted ||
                    product.StatusId == (long)ProductStatusEnum.ProductStatus_Draft ||
                    product.StatusId == (long)ProductStatusEnum.ProductStatus_NotSell ||
                    product.StatusId == (long)ProductStatusEnum.ProductStatus_Soo)
                    Add("product_inactive", "این محصول در کاتالوگ قابل فروش نیست؛ محصول شما ناموجود نمایش داده می‌شود.");
                if (items.Count > 0 && !items.Any(i => i.Active))
                    Add("item_inactive", "عرضه این محصول را غیرفعال کرده‌اید؛ محصول شما ناموجود نمایش داده می‌شود.");
                var sellable = items.Any(i => i.Active && i.SystemActive && i.Quantity > 0 && i.BasePrice > 0 && i.Price > 0);
                if (value.Reasons.Count == 0 && !sellable)
                    Add("no_sellable_variant", "هیچ تنوع فعال و قابل فروشی با قیمت و موجودی معتبر ندارید؛ محصول شما ناموجود نمایش داده می‌شود.");
                value.IsAvailable = value.Reasons.Count == 0 && sellable;
                result[product.Id] = value;
            }
            return result;
        }
    }
}
