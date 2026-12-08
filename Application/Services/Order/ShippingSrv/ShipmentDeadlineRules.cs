using Entities.Entities.ShippingField;
using System;

namespace Application.Services.Order.ShippingSrv
{
    public static class ShipmentDeadlineRules
    {
        public const string SellerConfirmExpiredReason = "SellerConfirmExpired";
        public const int MinExtendMinutes = 15;
        public const int MaxExtendMinutes = 1440;
        public const int DefaultExtendMinutes = 60;

        public static bool IsValidMinutes(int minutes) => minutes >= MinExtendMinutes && minutes <= MaxExtendMinutes;

        public static bool CanExtend(ShipmentStatusEnum status, string failureReason) =>
            failureReason != ShipmentLifecycleRules.ScheduledCourierDispatchPending &&
            (status == ShipmentStatusEnum.AwaitingSellerConfirm || status == ShipmentStatusEnum.Preparing ||
             (status == ShipmentStatusEnum.Failed && string.Equals(failureReason, SellerConfirmExpiredReason, StringComparison.Ordinal)));

        public static DateTime NewDeadline(DateTime? current, DateTime nowUtc, int minutes) =>
            ((current.HasValue && current.Value > nowUtc) ? current.Value : nowUtc).AddMinutes(minutes);
    }
}
