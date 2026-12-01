using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    public static class HesabfaCatalogRules
    {
        public static readonly string[] Writable = { "Code","Name","ItemType","Unit","SubUnit","ConversionFactor","Barcode","BuyPrice","SellPrice",
            "PurchasesTitle","SalesTitle","Tag","Description","ProductCode","Active","SalesTaxable","PurchaseTaxable",
            "TaxType","TaxId","TaxUnit","ReorderPoint","LeadTime","MinimumOrder","NodeFamily","PriceList" };

        public static string Limited(string value, int limit)
        {
            value = (value ?? "").Trim();
            if (value.Length <= limit) return value;
            var end = char.IsHighSurrogate(value[limit - 2]) ? limit - 2 : limit - 1;
            return value.Substring(0, end).TrimEnd() + "…";
        }

        public static Dictionary<string, object> Fields(HesabfaCatalogItem row, string prefix, string currency, string contactCode)
        {
            var multiplier = currency == "IRR" ? 10 : currency == "IRT" ? 1 : throw new HesabfaException("واحد پول کاتالوگ پشتیبانی نمی‌شود.");
            var price = checked(row.Price * multiplier);
            if (price <= 0 || price >= 1000000000000000m || row.ProviderId <= 0 || row.ItemType != 0 && row.ItemType != 1)
                throw new HesabfaException("قیمت یا مالکیت یکی از اقلام کاتالوگ معتبر نیست.");
            if (string.IsNullOrWhiteSpace(row.ProviderName))
                throw new HesabfaException("نام ارائه‌دهندهٔ کاتالوگ مشخص نیست؛ عنوان گروه با شناسه ساخته نمی‌شود.");
            var kind = row.VenueKind switch { "store" => "فروشگاه", "clinic" => "کلینیک", "groomer" => "آرایشگاه",
                "coach" => "مربی", "school" => "مدرسه", "pansion" => "پانسیون", "provider" => "ارائه‌دهنده", _ => throw new HesabfaException("نوع مرکز کاتالوگ معتبر نیست.") };
            var root = row.ItemType == 0 ? "کالاها" : "خدمات";
            return new Dictionary<string, object> { ["tag"] = prefix + row.RowKey, ["name"] = Limited(row.Name, 100), ["itemType"] = row.ItemType,
                ["unit"] = row.Unit, ["sellPrice"] = price, ["productCode"] = "PT-" + row.RowKey, ["active"] = true,
                ["nodeFamily"] = root + ":پاستیل:ارائه‌دهنده " + Limited(row.ProviderName, 60).Replace(':', '؛') + ":" + kind + " "
                    + row.VenueId.ToString(CultureInfo.InvariantCulture) + " — " + Limited(row.VenueName, 60).Replace(':', '؛'),
                ["description"] = Limited("ارائه‌دهنده: " + row.ProviderName.Trim() + " | شخص حسابفا: " + contactCode + " | " + row.RowKey + " | " + row.Name, 250) };
        }

        public static bool Equivalent(string field, JsonElement left, JsonElement right)
        {
            if (field == "NodeFamily")
            {
                var leftPath = left.ToString().Split(':').Select(x => x.Trim()).ToArray();
                var rightPath = right.ToString().Split(':').Select(x => x.Trim()).ToArray();
                // Documented goods root is plural; live readback uses the singular root.
                if (leftPath[0] == "کالاها") leftPath[0] = "کالا";
                if (rightPath[0] == "کالاها") rightPath[0] = "کالا";
                return leftPath.SequenceEqual(rightPath);
            }
            if (left.ValueKind == JsonValueKind.Number && right.ValueKind == JsonValueKind.Number
                && left.TryGetDecimal(out var a) && right.TryGetDecimal(out var b)) return a == b;
            if (left.ValueKind == JsonValueKind.Array && right.ValueKind == JsonValueKind.Array)
            {
                var aItems = left.EnumerateArray().ToArray(); var bItems = right.EnumerateArray().ToArray();
                return aItems.Length == bItems.Length && aItems.Select((value, i) => Equivalent(field, value, bItems[i])).All(x => x);
            }
            if (left.ValueKind == JsonValueKind.Object && right.ValueKind == JsonValueKind.Object)
            {
                var properties = left.EnumerateObject().ToArray();
                return properties.Length == right.EnumerateObject().Count() && properties.All(p => right.TryGetProperty(p.Name, out var other) && Equivalent(p.Name, p.Value, other));
            }
            return left.ToString() == right.ToString();
        }

        public static bool Matches(JsonElement item, IDictionary<string, object> desired) => desired.All(pair =>
            item.TryGetProperty(char.ToUpperInvariant(pair.Key[0]) + pair.Key.Substring(1), out var actual)
            && Equivalent(char.ToUpperInvariant(pair.Key[0]) + pair.Key.Substring(1), actual, JsonSerializer.SerializeToElement(pair.Value)));

        public static void Verify(JsonElement saved, IDictionary<string, object> desired, JsonElement? original)
        {
            if (string.IsNullOrWhiteSpace(HesabfaProviderProfileRules.Value(saved, "Code")) || !Matches(saved, desired))
                throw new HesabfaException("اطلاعات ذخیره‌شدهٔ کاتالوگ با منبع تطبیق ندارد.");
            if (!original.HasValue) return;
            foreach (var field in Writable.Append("Stock"))
                if (!desired.ContainsKey(HesabfaProviderProfileRules.Camel(field)) && original.Value.TryGetProperty(field, out var before)
                    && (!saved.TryGetProperty(field, out var after) || !Equivalent(field, before, after)))
                    throw new HesabfaException("یکی از اطلاعات مستقل کاتالوگ تغییر کرده است: " + field);
        }
    }
}
