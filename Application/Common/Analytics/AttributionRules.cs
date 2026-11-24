using System;
using System.Collections.Generic;
using System.Globalization;

namespace Application.Common.Analytics;

public sealed record AttributionSource(string Kind, long VendorId, Guid LinkId);

public static class AttributionRules
{
    public const string HeaderName = "X-Pastil-Attribution";
    public static AttributionSource Select(string header, string kind, long actualVendorId)
    {
        if (string.IsNullOrEmpty(header) || header.Length > 650 || actualVendorId <= 0) return null;
        var entries = header.Split(',');
        if (entries.Length > 6) return null;
        var kinds = new HashSet<string>(StringComparer.Ordinal);
        AttributionSource selected = null;
        foreach (var entry in entries)
        {
            var parts = entry.Split(':');
            if (parts.Length != 3 || parts[0] is not ("store" or "clinic" or "groomer" or "coach" or "school" or "pansion")
                || !kinds.Add(parts[0]) || parts[1].Length > 18 || parts[1].Length == 0 || parts[1][0] == '0'
                || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0
                || parts[2].Length != 36 || !Guid.TryParseExact(parts[2], "D", out var link) || link == Guid.Empty)
                return null;
            if (parts[0] == kind && id == actualVendorId) selected = new(parts[0], id, link);
        }
        return selected;
    }
}
