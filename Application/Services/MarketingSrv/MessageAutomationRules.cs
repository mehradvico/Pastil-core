using System;
using System.Globalization;

namespace Application.Services.MarketingSrv
{
    public static class MessageAutomationRules
    {
        public static bool InWindow(DateTime now, DateTime due, TimeSpan grace) => now >= due && now < due + grace;

        public static bool IsLocalPath(string path) => !string.IsNullOrWhiteSpace(path)
            && path.StartsWith("/", StringComparison.Ordinal) && !path.StartsWith("//", StringComparison.Ordinal)
            && !path.Contains('\\') && !path.Contains('\r') && !path.Contains('\n');

        public static string EventPath(string path, string key)
        {
            if (!IsLocalPath(path)) throw new ArgumentException("A local notification target is required.", nameof(path));
            return path + (path.Contains('?') ? "&" : "?") + "notification_event=" + Uri.EscapeDataString(key);
        }

        public static string Amount(double value) => value.ToString("N0", CultureInfo.GetCultureInfo("fa-IR"));
        public static string DateKey(DateTime date) => date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
    }
}
