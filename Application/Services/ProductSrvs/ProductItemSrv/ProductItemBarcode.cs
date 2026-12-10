using Entities.Entities;
using System.Linq;

namespace Application.Services.ProductSrvs.ProductItemSrv
{
    public static class ProductItemBarcode
    {
        public static string Normalize(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            return new string(text.Trim().Select(c => c switch
            {
                >= '۰' and <= '۹' => (char)('0' + c - '۰'),
                >= '٠' and <= '٩' => (char)('0' + c - '٠'),
                _ => c
            }).ToArray());
        }

        public static IQueryable<ProductItem> Matching(IQueryable<ProductItem> items, string prefix, long? storeId = null)
        {
            var matches = items.Where(i => !i.Deleted && i.Barcode != null && i.Barcode.StartsWith(prefix));
            return storeId.HasValue ? matches.Where(i => i.StoreId == storeId.Value) : matches;
        }
    }
}
