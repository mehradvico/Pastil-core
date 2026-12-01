using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Application.Common.Analytics;

public sealed record ConsentedPaymentContext(string AnonymousId, string SessionId, byte Consent, DateTime ObservedAtUtc);

public static class PaymentAnalyticsContextRules
{
    public const string HeaderName = "X-Pastil-Analytics-Context";
    public const int MaximumHeaderLength = 512;
    public static ConsentedPaymentContext Parse(string header, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(header) || header.Length > MaximumHeaderLength) return null;
        foreach (var character in header) if (character < 0x20 || character > 0x7e) return null;
        try
        {
            using var document = JsonDocument.Parse(header, new JsonDocumentOptions { MaxDepth = 3 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var fields = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in root.EnumerateObject())
                if (!fields.Add(field.Name) || field.Name is not ("v" or "anonymousId" or "sessionId" or "consent" or "observedAt")) return null;
            if (fields.Count != 5 || !root.GetProperty("v").TryGetInt32(out var version) || version != 1) return null;
            var anonymous = root.GetProperty("anonymousId"); var session = root.GetProperty("sessionId"); var consent = root.GetProperty("consent");
            if (anonymous.ValueKind != JsonValueKind.String || session.ValueKind != JsonValueKind.String || consent.ValueKind != JsonValueKind.String) return null;
            var anonymousId = anonymous.GetString(); var sessionId = session.GetString();
            if (!OpaqueId(anonymousId, 'a') || !OpaqueId(sessionId, 's')) return null;
            var level = consent.GetString() switch { "analytics" => (byte)2, "full" => (byte)3, _ => (byte)0 };
            if (level == 0 || !root.GetProperty("observedAt").TryGetInt64(out var observed)) return null;
            var at = DateTimeOffset.FromUnixTimeMilliseconds(observed);
            if (at > now.AddSeconds(60) || at < now.AddMinutes(-30)) return null;
            return new(anonymousId, sessionId, level, at.UtcDateTime);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or ArgumentException or KeyNotFoundException or OverflowException) { return null; }
    }
    private static bool OpaqueId(string value, char prefix)
    {
        if (value is null || value.Length != 34 || value[0] != prefix || value[1] != '_') return false;
        var nonzero = false;
        for (var index = 2; index < value.Length; index++)
        {
            var character = value[index];
            if (!(character >= '0' && character <= '9' || character >= 'a' && character <= 'f')) return false;
            nonzero |= character != '0';
        }
        return nonzero;
    }
}
