using System;

namespace Application.Common.Helpers
{
    internal static class VenueBookingDates
    {
        private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

        internal static DateTime TehranNow() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Tehran);

        internal static DateTime TehranToUtc(DateTime localDate) =>
            TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localDate, DateTimeKind.Unspecified), Tehran);

        internal static DateTime EarliestBookingDay(int leadDays = 2) => TehranNow().Date.AddDays(leadDays);
    }
}
