using System;

namespace Application.Services.MarketingSrv
{
    public static class MarketingQuietHours
    {
        private static readonly TimeZoneInfo TehranTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");
        private static readonly TimeSpan PushMorningStart = new(9, 0, 0);
        private static readonly TimeSpan PushEveningCutoff = new(21, 30, 0);

        public static DateTime TehranNow() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TehranTimeZone);

        public static bool IsPushAllowed(DateTime tehranTime)
        {
            var t = tehranTime.TimeOfDay;
            return t >= PushMorningStart && t < PushEveningCutoff;
        }

        public static DateTime PushWindowDate(DateTime tehranTime) =>
            tehranTime.TimeOfDay >= PushEveningCutoff ? tehranTime.Date.AddDays(1) : tehranTime.Date;

        public static bool IsSmsAllowed(DateTime tehranTime) => IsInsideSmsWindow(tehranTime, new TimeSpan(9, 0, 0), new TimeSpan(21, 0, 0));

        private static bool IsInsideSmsWindow(DateTime tehranTime, TimeSpan start, TimeSpan end)
        {
            var t = tehranTime.TimeOfDay;
            if (tehranTime.DayOfWeek == DayOfWeek.Friday && start < new TimeSpan(11, 0, 0))
                start = new TimeSpan(11, 0, 0);
            return t >= start && t < end;
        }
    }
}
