using Entities.Entities.ShippingField;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.Order.ShippingSrv
{
    public static class ShipmentLifecycleRules
    {
        public const string ScheduledCourierDispatchPrefix = "ScheduledCourierDispatch";
        public const string ScheduledCourierDispatchPending = ScheduledCourierDispatchPrefix + "Pending";
        public const string ScheduledCourierDispatchRejected = ScheduledCourierDispatchPrefix + "Rejected: ";

        /// <summary>بعد از «تحویل شد» تا این مدت مشتری می‌تواند «تحویل نگرفتم» بزند (میاره بعد از ۳ ساعت گزارش مشکل نمی‌پذیرد).</summary>
        public static readonly TimeSpan DisputeWindow = TimeSpan.FromHours(3);

        public static bool IsTerminal(ShipmentStatusEnum status) =>
            status is ShipmentStatusEnum.Delivered or ShipmentStatusEnum.Cancelled or ShipmentStatusEnum.Failed;

        public static int Rank(ShipmentStatusEnum status) => status switch
        {
            ShipmentStatusEnum.Pending => 0,
            ShipmentStatusEnum.AwaitingSellerConfirm => 1,
            ShipmentStatusEnum.Preparing => 2,
            ShipmentStatusEnum.Requested => 3,
            ShipmentStatusEnum.Accepted => 4,
            ShipmentStatusEnum.PickedUp => 5,
            ShipmentStatusEnum.Delivered => 6,
            _ => -1
        };

        public static bool CanAdvance(ShipmentStatusEnum current, ShipmentStatusEnum next)
        {
            if (IsTerminal(current))
                return false;
            if (next is ShipmentStatusEnum.Cancelled or ShipmentStatusEnum.Failed)
                return true;
            return Rank(next) > Rank(current);
        }

        public static bool IsCodeVisible(ShipmentStatusEnum? status) =>
            status is ShipmentStatusEnum.PickedUp or ShipmentStatusEnum.Delivered;

        public static bool InDisputeWindow(DateTime? deliveredAtUtc, DateTime nowUtc) =>
            deliveredAtUtc.HasValue && nowUtc - deliveredAtUtc.Value <= DisputeWindow;

        public static bool MayRetryCourier(int retryCount, DateTime? slotEndUtc, DateTime nowUtc, int minDeliveryMinutes, int confirmMinutes)
        {
            if (retryCount >= 1 || !slotEndUtc.HasValue)
                return false;
            var latestUseful = slotEndUtc.Value.AddMinutes(-Math.Max(0, minDeliveryMinutes));
            return latestUseful > nowUtc.AddMinutes(Math.Max(15, Math.Min(confirmMinutes, 30)));
        }

        public static bool ShouldAskReceived(IReadOnlyCollection<DateTime?> activeSlotEndsUtc, DateTime nowUtc) =>
            activeSlotEndsUtc.Count > 0 && activeSlotEndsUtc.All(end => end.HasValue && end.Value <= nowUtc);

        public static bool ShouldAlertSellerNotReady(DateTime createdAtUtc, DateTime? deadlineUtc, DateTime? alreadyNotifiedAtUtc, DateTime nowUtc, int alertMinutes)
        {
            if (alertMinutes <= 0 || alreadyNotifiedAtUtc.HasValue)
                return false;
            if (deadlineUtc.HasValue && nowUtc >= deadlineUtc.Value)
                return false;
            return nowUtc >= createdAtUtc.AddMinutes(alertMinutes);
        }

        private static readonly string[] PersianWeekdays =
            { "یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه", "شنبه" };

        public static string DeadlineText(DateTime deadlineUtc, DateTime nowUtc)
        {
            var deadline = ShippingSlotRules.ToTehran(deadlineUtc);
            var days = (deadline.Date - ShippingSlotRules.ToTehran(nowUtc).Date).Days;
            var time = $"ساعت {ShippingSlotRules.FormatTime(deadline.TimeOfDay)}";
            if (days <= 0)
                return time;
            return days == 1 ? $"فردا {time}" : $"{PersianWeekdays[(int)deadline.DayOfWeek]} {time}";
        }

        public static string FormatHour(TimeSpan time) =>
            time.Minutes == 0 ? time.Hours.ToString() : $"{time.Hours}:{time.Minutes:D2}";

        public static string ForSmsToken(string value, int maxLength = 100)
        {
            var clean = string.Join(' ', (value ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).Replace(' ', '‌');
            return clean.Length > maxLength ? clean.Substring(0, maxLength) : clean;
        }
    }
}
