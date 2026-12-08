using Entities.Entities.ShippingField;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.Order.ShippingSrv
{
    public static class ShippingSlotRules
    {
        private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

        public static DateTime ToTehran(DateTime utc) =>
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Tehran);

        public static DateTime ToUtc(DateTime tehranDate, TimeSpan time)
        {
            var local = DateTime.SpecifyKind(tehranDate.Date + time, DateTimeKind.Unspecified);
            return TimeZoneInfo.ConvertTimeToUtc(local, Tehran);
        }

        public static bool IsDateInWindow(DateTime date, DateTime nowUtc, int horizonDays)
        {
            var today = ToTehran(nowUtc).Date;
            var offset = (date.Date - today).Days;
            return offset >= 1 && offset <= Math.Max(1, horizonDays);
        }

        public static bool IsFeasible(DateTime date, TimeSpan endTime, DateTime nowUtc, int prepMinutes, int bufferMinutes, int minDeliveryMinutes)
        {
            var readyAt = nowUtc.AddMinutes(Math.Max(0, prepMinutes) + Math.Max(0, bufferMinutes));
            return LatestPickup(ToUtc(date, endTime), minDeliveryMinutes) >= readyAt;
        }

        public static int HorizonDays(int baseDays, int prepMinutes) =>
            Math.Max(1, baseDays) + (int)Math.Ceiling(Math.Max(0, prepMinutes) / 1440.0);

        public static DateTime ReadyDeadline(DateTime slotEndUtc, int minDeliveryMinutes) =>
            LatestPickup(slotEndUtc, minDeliveryMinutes).AddMinutes(-MinPickupFromNowMinutes);

        public static DateTime? CourierRequestOpensAtUtc(
            ShippingProviderEnum provider, bool isExpress, DateTime? slotStartUtc) =>
            provider == ShippingProviderEnum.Miare && !isExpress && slotStartUtc.HasValue
                ? DateTime.SpecifyKind(slotStartUtc.Value, DateTimeKind.Utc)
                : null;

        public static DateTime? ScheduledCourierDeadlineUtc(ShippingProviderEnum provider, bool isExpress,
            DateTime? slotEndUtc, DateTime? readyDeadlineUtc, int minDeliveryMinutes) =>
            provider == ShippingProviderEnum.Miare && !isExpress && slotEndUtc.HasValue
                ? DateTime.SpecifyKind(readyDeadlineUtc ?? ReadyDeadline(slotEndUtc.Value, minDeliveryMinutes), DateTimeKind.Utc)
                : null;

        public static DateTime SellerConfirmDeadline(
            DateTime paidAtUtc, DateTime slotEndUtc, int confirmMinutes, int minDeliveryMinutes,
            IReadOnlyCollection<(DayOfWeek Day, TimeSpan Open, TimeSpan Close)> storeHours = null)
        {
            var byDuration = AddWorkingMinutes(paidAtUtc, Math.Max(1, confirmMinutes), storeHours);
            var bySlot = ReadyDeadline(slotEndUtc, minDeliveryMinutes).AddMinutes(-5);
            return byDuration < bySlot ? byDuration : bySlot;
        }

        public static DateTime AddWorkingMinutes(
            DateTime startUtc, int minutes, IReadOnlyCollection<(DayOfWeek Day, TimeSpan Open, TimeSpan Close)> storeHours)
        {
            var plain = startUtc.AddMinutes(minutes);
            var intervals = (storeHours ?? Array.Empty<(DayOfWeek Day, TimeSpan Open, TimeSpan Close)>())
                .Where(item => item.Close > item.Open)
                .ToList();
            if (intervals.Count == 0)
                return plain;

            var local = ToTehran(startUtc);
            var date = local.Date;
            var timeOfDay = local.TimeOfDay;
            var remaining = TimeSpan.FromMinutes(minutes);
            for (var day = 0; day < 15; day++)
            {
                foreach (var interval in intervals.Where(item => item.Day == date.DayOfWeek).OrderBy(item => item.Open))
                {
                    if (timeOfDay >= interval.Close)
                        continue;
                    var from = timeOfDay > interval.Open ? timeOfDay : interval.Open;
                    var available = interval.Close - from;
                    if (remaining <= available)
                        return ToUtc(date, from + remaining);
                    remaining -= available;
                }
                date = date.AddDays(1);
                timeOfDay = TimeSpan.Zero;
            }
            return plain;
        }

        public const int ReadyUrgentAfterMinutes = 30;

        public static int ReadyNudgeStage(DateTime anchorUtc, DateTime readyDeadlineUtc, DateTime? lastReminderUtc, DateTime nowUtc)
        {
            if (nowUtc < anchorUtc)
                return 0;
            if (lastReminderUtc == null || lastReminderUtc.Value < anchorUtc)
                return 1;
            var urgentAt = lastReminderUtc.Value.AddMinutes(ReadyUrgentAfterMinutes);
            if (lastReminderUtc.Value < anchorUtc.AddMinutes(ReadyUrgentAfterMinutes) && nowUtc >= urgentAt && urgentAt < readyDeadlineUtc)
                return 2;
            return 0;
        }

        public static DateTime LatestPickup(DateTime slotEndUtc, int minDeliveryMinutes) =>
            slotEndUtc.AddMinutes(-Math.Max(0, minDeliveryMinutes));

        public const int MinPickupFromNowMinutes = 30;

        public static DateTime DefaultPickup(DateTime slotStartUtc, DateTime nowUtc, int pickupLeadMinutes)
        {
            var ideal = slotStartUtc.AddMinutes(-Math.Max(0, pickupLeadMinutes));
            var earliest = nowUtc.AddMinutes(MinPickupFromNowMinutes);
            return ideal > earliest ? ideal : earliest;
        }

        public static bool IsWithinStoreHours(
            DayOfWeek day, TimeSpan slotStart, TimeSpan slotEnd, int minDeliveryMinutes,
            IReadOnlyCollection<(DayOfWeek Day, TimeSpan Open, TimeSpan Close)> storeHours)
        {
            var earliestPickup = slotStart + TimeSpan.FromMinutes(MinPickupFromNowMinutes);
            var latestPickup = slotEnd - TimeSpan.FromMinutes(Math.Max(0, minDeliveryMinutes));
            if (earliestPickup >= latestPickup)
                return false;

            return storeHours == null || storeHours.Count == 0
                || storeHours.Any(interval => interval.Day == day && interval.Open <= slotStart && slotEnd <= interval.Close);
        }

        public static DateTime NextOpenAtOrAfter(
            DateTime utc, IReadOnlyCollection<(DayOfWeek Day, TimeSpan Open, TimeSpan Close)> storeHours)
        {
            var intervals = (storeHours ?? Array.Empty<(DayOfWeek Day, TimeSpan Open, TimeSpan Close)>())
                .Where(item => item.Close > item.Open)
                .ToList();
            if (intervals.Count == 0)
                return utc;
            var local = ToTehran(utc);
            var date = local.Date;
            var timeOfDay = local.TimeOfDay;
            for (var day = 0; day < 15; day++)
            {
                foreach (var interval in intervals.Where(item => item.Day == date.DayOfWeek).OrderBy(item => item.Open))
                {
                    if (timeOfDay >= interval.Close)
                        continue;
                    return ToUtc(date, timeOfDay > interval.Open ? timeOfDay : interval.Open);
                }
                date = date.AddDays(1);
                timeOfDay = TimeSpan.Zero;
            }
            return utc;
        }

        public static DateTime ExpressPickup(DateTime nowUtc, int leadMinutes) =>
            nowUtc.AddMinutes(Math.Max(MinPickupFromNowMinutes, leadMinutes));

        public static string FormatTime(TimeSpan time) => $"{time.Hours:D2}:{time.Minutes:D2}";

        public static bool TryParseTime(string value, out TimeSpan time)
        {
            time = default;
            if (string.IsNullOrWhiteSpace(value) || !TimeSpan.TryParseExact(value.Trim(), @"hh\:mm", null, out time))
                return false;
            return time >= TimeSpan.Zero && time < TimeSpan.FromHours(24);
        }
    }
}
