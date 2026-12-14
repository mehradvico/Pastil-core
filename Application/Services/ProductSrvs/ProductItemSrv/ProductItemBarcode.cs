using Entities.Entities;
using System;
using System.Linq;

namespace Application.Services.ProductSrvs.ProductItemSrv
{
    public static class ProductItemBarcode
    {
        internal const string ClinicCodePrefix = "9000";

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

        internal static string NormalizeForCatalogImport(string text)
        {
            var barcode = Normalize(text);
            return barcode?.StartsWith(ClinicCodePrefix, StringComparison.Ordinal) == true ? null : barcode;
        }

        public static IQueryable<ProductItem> Matching(IQueryable<ProductItem> items, string prefix, long? storeId = null)
        {
            var matches = items.Where(i => !i.Deleted && i.Barcode != null && i.Barcode.StartsWith(prefix));
            return storeId.HasValue ? matches.Where(i => i.StoreId == storeId.Value) : matches;
        }
    }
}
