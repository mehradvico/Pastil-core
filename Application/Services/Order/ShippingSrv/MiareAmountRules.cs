using System;
using System.Text.Json;

namespace Application.Services.Order.ShippingSrv
{
    public static class MiareAmountRules
    {
        public static bool IsRial(string unit)
        {
            var value = (unit ?? string.Empty).Trim();
            return value.Equals("Rial", StringComparison.OrdinalIgnoreCase)
                   || value.Equals("IRR", StringComparison.OrdinalIgnoreCase)
                   || value.Equals("ریال", StringComparison.Ordinal);
        }

        /// <summary>عدد خام میاره را بدون تغییر به‌عنوان تومان استفاده می‌کند.</summary>
        public static double ToToman(double raw, string unit) => raw;

        /// <summary>مبلغ تومانی میاره را برای ProviderCost به ریال تبدیل می‌کند.</summary>
        public static double ToRial(double raw, string unit) => raw * 10.0;

        public static bool TryReadProviderCostRial(JsonElement payload, string unit, out double cost)
        {
            cost = 0;
            if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("delivery_cost", out var value) ||
                value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var raw) || raw < 0)
                return false;
            cost = ToRial(raw, unit);
            return double.IsFinite(cost);
        }
    }
}
