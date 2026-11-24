using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Application.Services.ReserveCompleteSrv
{
    public sealed class InvoiceDataException : Exception
    {
        public string Code { get; }
        public InvoiceDataException(string code, string message) : base(message) { Code = code; }
    }

    public class ReserveInvoiceLine
    {
        public string Name { get; set; }
        public decimal? Quantity { get; set; }
        public decimal? UnitPrice { get; set; }
        public decimal? NetAmount { get; set; }
        public decimal? TaxAmount { get; set; }
        public decimal? TaxPercent { get; set; }
        public decimal? DiscountAmount { get; set; }
        public decimal? TotalAmount { get; set; }
        public long? MatchedPackageId { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ReserveInvoiceLineSuggestion Suggestion { get; internal set; }
        // Kept for clients of the original image analysis response.
        public long? PackageId => MatchedPackageId;
        public decimal? Price => TotalAmount;
    }

    public class ReserveInvoiceFinancialDraft
    {
        public string InvoiceCurrency { get; set; } = "IRT";
        /// <summary>Currency of the numbers in this payload. Null means InvoiceCurrency.</summary>
        public string AmountsCurrency { get; set; }
        public decimal? Subtotal { get; set; }
        public decimal? TaxAmount { get; set; }
        public decimal? TaxPercent { get; set; }
        public decimal? DiscountAmount { get; set; }
        public decimal? FinalAmount { get; set; }
        public List<ReserveInvoiceLine> Items { get; set; } = new();
    }

    public sealed class ReserveInvoiceFinancials : ReserveInvoiceFinancialDraft
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string ContentSha256 { get; set; }
        public string Currency => "IRT";
        public bool RequiresConfirmation => true;
        public List<string> Warnings { get; set; } = new();
    }

    public sealed class ReserveInvoiceFinancialConfirm
    {
        public bool Confirmed { get; set; }
        public long InvoiceId { get; set; }
        public string ContentSha256 { get; set; }
        public ReserveInvoiceFinancialDraft Financials { get; set; }
    }

    public static class ReserveInvoiceFinancialRules
    {
        public static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        private const decimal MaximumAmount = 1000000000000m;

        public static string Currency(string value)
        {
            var currency = value?.Trim().ToUpperInvariant();
            if (currency != "IRR" && currency != "IRT")
                throw Error("INVOICE_CURRENCY_INVALID", "واحد فاکتور باید IRT (تومان) یا IRR (ریال) باشد.");
            return currency;
        }

        public static ReserveInvoiceFinancials Normalize(ReserveInvoiceFinancialDraft input)
        {
            if (input == null) throw Error("INVOICE_FINANCIALS_REQUIRED", "اطلاعات مالی فاکتور الزامی است.");
            var source = Currency(input.InvoiceCurrency);
            var divisor = Currency(input.AmountsCurrency ?? source) == "IRR" ? 10m : 1m;
            decimal? Money(decimal? value)
            {
                if (value == null) return null;
                if (value < 0 || value > MaximumAmount)
                    throw Error("INVOICE_AMOUNT_INVALID", "مبلغ فاکتور معتبر نیست.");
                return decimal.Round(value.Value / divisor, 2, MidpointRounding.AwayFromZero);
            }
            if (input.Items?.Count > 100) throw Error("INVOICE_TOO_MANY_ROWS", "حداکثر ۱۰۰ ردیف فاکتور مجاز است.");
            var output = new ReserveInvoiceFinancials
            {
                InvoiceCurrency = source, AmountsCurrency = "IRT", Subtotal = Money(input.Subtotal),
                TaxAmount = Money(input.TaxAmount), TaxPercent = Percent(input.TaxPercent),
                DiscountAmount = Money(input.DiscountAmount), FinalAmount = Money(input.FinalAmount)
            };
            foreach (var row in input.Items ?? new())
            {
                if (row == null || string.IsNullOrWhiteSpace(row.Name) || row.Name.Trim().Length > 300
                    || row.Quantity <= 0 || row.Quantity > 1000000 || row.MatchedPackageId <= 0)
                    throw Error("INVOICE_ROW_INVALID", "نام، تعداد یا شناسهٔ پکیج ردیف فاکتور معتبر نیست.");
                output.Items.Add(new ReserveInvoiceLine
                {
                    Name = row.Name.Trim(), Quantity = row.Quantity, UnitPrice = Money(row.UnitPrice),
                    NetAmount = Money(row.NetAmount), TaxAmount = Money(row.TaxAmount), TaxPercent = Percent(row.TaxPercent),
                    DiscountAmount = Money(row.DiscountAmount), TotalAmount = Money(row.TotalAmount),
                    MatchedPackageId = row.MatchedPackageId
                });
            }
            // Header values are evidence from the invoice. Never replace them with catalog totals or infer missing tax.
            return output;
        }

        public static ReserveInvoiceFinancials ParseSuggestion(string json, string sourceCurrency, ISet<long> allowedPackageIds)
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw Error("INVOICE_AI_RESULT_INVALID", "نتیجهٔ تشخیص فاکتور معتبر نیست.");
            sourceCurrency = Currency(sourceCurrency);
            bool unreadable = false;
            decimal? Read(JsonElement element, string name, string expectedUnit)
            {
                if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return null;
                var number = Number(value, expectedUnit);
                var inRange = expectedUnit switch
                {
                    "%" => number is >= 0 and <= 100,
                    null => number is > 0 and <= 1000000, // quantity
                    _ => number is >= 0 and <= MaximumAmount
                };
                if (inRange) return number;
                unreadable = true;
                return null;
            }
            var input = new ReserveInvoiceFinancialDraft
            {
                InvoiceCurrency = sourceCurrency, Subtotal = Read(root, "subtotal", sourceCurrency), TaxAmount = Read(root, "taxAmount", sourceCurrency),
                TaxPercent = Read(root, "taxPercent", "%"), DiscountAmount = Read(root, "discountAmount", sourceCurrency), FinalAmount = Read(root, "finalAmount", sourceCurrency)
            };
            if (root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                if (items.GetArrayLength() > 100) throw Error("INVOICE_TOO_MANY_ROWS", "حداکثر ۱۰۰ ردیف فاکتور مجاز است.");
                foreach (var item in items.EnumerateArray().Take(100))
                {
                    if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("name", out var name)
                        || name.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(name.GetString())) continue;
                    var idNode = item.TryGetProperty("matchedPackageId", out var proposed) ? proposed
                        : item.TryGetProperty("packageId", out proposed) ? proposed : default;
                    var id = Number(idNode, null);
                    long? packageId = id is > 0 and <= long.MaxValue && decimal.Truncate(id.Value) == id.Value
                        && allowedPackageIds.Contains((long)id.Value) ? (long)id.Value : null;
                    input.Items.Add(new ReserveInvoiceLine
                    {
                        Name = name.GetString(), Quantity = Read(item, "quantity", null), UnitPrice = Read(item, "unitPrice", sourceCurrency),
                        NetAmount = Read(item, "netAmount", sourceCurrency), TaxAmount = Read(item, "taxAmount", sourceCurrency), TaxPercent = Read(item, "taxPercent", "%"),
                        DiscountAmount = Read(item, "discountAmount", sourceCurrency), TotalAmount = Read(item, "totalAmount", sourceCurrency) ?? Read(item, "price", sourceCurrency),
                        MatchedPackageId = packageId
                    });
                }
            }
            var result = Normalize(input);
            if (unreadable) result.Warnings.Add("INVOICE_NUMBER_UNREADABLE");
            return result;
        }

        // Validate the grouping before removing separators. Decimal.TryParse alone accepts "12,34" as 1234.
        private static readonly Regex PrintedNumber = new(
            @"^(?<value>[+-]?(?:[0-9]+|[0-9]{1,3}(?:[, ][0-9]{3})+)(?:\.[0-9]+)?)\s*(?<unit>IRR|IRT|ریال|﷼|تومان|تومن|%)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

        private static decimal? Number(JsonElement value, string expectedUnit)
        {
            if (value.ValueKind == JsonValueKind.Number) return value.TryGetDecimal(out var number) ? number : null;
            if (value.ValueKind != JsonValueKind.String) return null;
            var raw = value.GetString().Trim();
            if (raw.Length is 0 or > 64) return null;
            var text = string.Concat(raw.Select(c => c switch
            {
                >= '۰' and <= '۹' => (char)('0' + c - '۰'),
                >= '٠' and <= '٩' => (char)('0' + c - '٠'),
                '٬' or '،' => ',', '٫' => '.', '٪' => '%', 'ي' => 'ی',
                '\u00a0' or '\u202f' => ' ', _ => c
            }));
            var match = PrintedNumber.Match(text);
            if (!match.Success) return null;
            var unit = match.Groups["unit"].Value.ToUpperInvariant() switch
            {
                "ریال" or "﷼" => "IRR", "تومان" or "تومن" => "IRT", var other => other
            };
            if (unit.Length > 0 && unit != expectedUnit) return null;
            return decimal.TryParse(match.Groups["value"].Value.Replace(",", "").Replace(" ", ""),
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        }

        private static decimal? Percent(decimal? value)
        {
            if (value < 0 || value > 100) throw Error("INVOICE_TAX_PERCENT_INVALID", "درصد مالیات باید بین صفر و صد باشد.");
            return value.HasValue ? decimal.Round(value.Value, 4) : null;
        }

        private static InvoiceDataException Error(string code, string message) => new(code, message);
    }
}
