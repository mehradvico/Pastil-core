using System;
using System.Text.Json;

namespace Application.Services.Order.ShippingSrv
{
    public sealed class TipaxCallback
    {
        public string TraceCode { get; private set; }
        public string CorrelationId { get; private set; }
        public string TrackingCode { get; private set; }
        public bool? Success { get; private set; }

        // The order response shape and the API result envelope can both be returned by the gateway.
        // Pastil submits exactly one package and sets customTitle to the same merchant trace.
        public static TipaxCallback Parse(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object) return null;
            var data = Field(root, "data");
            var body = data.ValueKind == JsonValueKind.Object ? data : root;
            var items = Field(body, "trackingCodesWithTitles");
            if (items.ValueKind == JsonValueKind.Array && items.GetArrayLength() > 1) return null;
            var item = items.ValueKind == JsonValueKind.Array && items.GetArrayLength() == 1 ? items[0] : default;
            var trace = Text(body, "secondaryTraceCode") ?? Text(body, "traceCode") ?? Text(root, "secondaryTraceCode") ??
                Text(root, "traceCode") ?? Text(item, "customTitle");
            var barcode = Text(item, "trackingCode") ?? Text(body, "trackingCode") ?? Text(body, "barcode");
            var correlation = Text(body, "correlationId") ?? Text(root, "correlationId");
            var result = Field(root, "isSuccess");
            if (result.ValueKind == JsonValueKind.Undefined) result = Field(body, "isSuccess");
            var errors = Field(root, "errors");
            var hasError = !string.IsNullOrWhiteSpace(Text(root, "error")) ||
                (errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0);
            if (trace?.Length > 64 || correlation?.Length > 128 || (barcode != null && !TipaxShipmentService.ValidBarcode(barcode)) ||
                (trace == null && correlation == null && barcode == null)) return null;
            return new TipaxCallback
            {
                TraceCode = trace, CorrelationId = correlation, TrackingCode = barcode,
                Success = result.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ when hasError => false, _ => null }
            };
        }

        private static JsonElement Field(JsonElement value, string key)
        {
            if (value.ValueKind == JsonValueKind.Object)
                foreach (var property in value.EnumerateObject())
                    if (string.Equals(property.Name, key, StringComparison.OrdinalIgnoreCase)) return property.Value;
            return default;
        }

        private static string Text(JsonElement value, string key)
        {
            var field = Field(value, key);
            var text = field.ValueKind == JsonValueKind.String ? field.GetString()?.Trim() : null;
            return string.IsNullOrEmpty(text) ? null : text;
        }
    }
}
