using System;
using System.Collections.Concurrent;

namespace Application.Services.PastilAISrv.Provider
{
    public static class PastilAiProviderCooldown
    {
        private static readonly ConcurrentDictionary<string, DateTime> Until = new(StringComparer.OrdinalIgnoreCase);

        public static TimeSpan? Compute(int? httpStatus, string errorCode)
        {
            if (httpStatus is 401 or 402 or 403 or 404)
                return TimeSpan.FromMinutes(15);
            if (httpStatus == 429)
                return TimeSpan.FromMinutes(5);
            if (string.Equals(errorCode, "timeout", StringComparison.OrdinalIgnoreCase))
                return TimeSpan.FromMinutes(2);
            if (string.Equals(errorCode, "provider_exception", StringComparison.OrdinalIgnoreCase))
                return TimeSpan.FromMinutes(5);
            return null;
        }

        public static void MarkFailed(string provider, int? httpStatus, string errorCode)
        {
            var span = Compute(httpStatus, errorCode);
            if (span.HasValue && !string.IsNullOrWhiteSpace(provider))
                Until[provider] = DateTime.UtcNow + span.Value;
        }

        public static void MarkSucceeded(string provider)
        {
            if (!string.IsNullOrWhiteSpace(provider))
                Until.TryRemove(provider, out _);
        }

        public static void Clear() => Until.Clear();

        public static bool IsCoolingDown(string provider) =>
            !string.IsNullOrWhiteSpace(provider) && Until.TryGetValue(provider, out var until) && until > DateTime.UtcNow;
    }
}
