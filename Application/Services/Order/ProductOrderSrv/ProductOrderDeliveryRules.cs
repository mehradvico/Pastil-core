using Application.Common.Enumerable;
using Entities.Entities;
using Entities.Entities.ShippingField;
using System;
using System.Linq;
using System.Linq.Expressions;
                      
namespace Application.Services.Order.ProductOrderSrv
{
    public static class ProductOrderDeliveryRules
    {
        public enum Decision
        {
            Allowed,
            AlreadyConfirmed,
            NotAllowed
        }

        private static readonly string SendLabel = ProductOrderStatusEnum.ProductOrderStatus_Send.ToString();
        private static readonly string DeliveredLabel = ProductOrderStatusEnum.ProductOrderStatus_Delivered.ToString();
        private static readonly string CanceledLabel = ProductOrderStateEnum.ProductOrderState_Canceled.ToString();

        public static Decision Decide(bool isPaid, string statusLabel, string stateLabel, bool? userReceived, bool receiptAsked = false)
        {
            if (userReceived == true)
                return Decision.AlreadyConfirmed;
            var statusOk = statusLabel == SendLabel
                || (receiptAsked && (statusLabel == DeliveredLabel || statusLabel == ProductOrderStatusEnum.ProductOrderStatus_Insert.ToString() || statusLabel == ProductOrderStatusEnum.ProductOrderStatus_Proccess.ToString()));
            if (!isPaid || !statusOk || stateLabel == CanceledLabel)
                return Decision.NotAllowed;
            return Decision.Allowed;
        }

        public static bool StaffMayChangeStatus(long currentStatusId, long newStatusId, long deliveredStatusId, bool? userReceived)
        {
            if (newStatusId == deliveredStatusId && currentStatusId != deliveredStatusId)
                return false;
            if (userReceived == true && newStatusId != currentStatusId)
                return false;
            return true;
        }

        public static string DeliveredStatusLabel => DeliveredLabel;

        public const int AutoConfirmAfterHours = 8;
        public const int WarnAfterHours = 6;
        internal const string WarnKeyPrefix = "orderwarn:";

        internal sealed class ConfirmationWindow
        {
            public string OrderId { get; init; }
            public long UserId { get; init; }
            public string OrderCode { get; init; }
            public DateTime? SentDate { get; init; }
            public DateTime? CarrierDeliveredAtUtc { get; init; }
            public bool CarrierDeliveryPending { get; init; }

            public DateTime? Deadline
            {
                get
                {
                    if (CarrierDeliveryPending || !SentDate.HasValue)
                        return null;
                    if (CarrierDeliveredAtUtc is DateTime timestamp)
                    {
                        var deliveredAt = DateTime.SpecifyKind(timestamp, DateTimeKind.Utc);
                        if (deliveredAt.ToLocalTime() > SentDate.Value)
                            return AutoConfirmDate(deliveredAt);
                    }
                    return AutoConfirmDate(SentDate.Value);
                }
            }
        }

        internal static readonly Expression<Func<ProductOrder, ConfirmationWindow>> SelectConfirmationWindow = order => new ConfirmationWindow
        {
            OrderId = order.Id,
            UserId = order.UserId,
            OrderCode = order.OrderCode,
            SentDate = order.SentDate,
            CarrierDeliveryPending = order.ProductOrderStores.Any(store => !store.Deleted
                && (store.ShippingProvider == ShippingProviderEnum.Miare || store.ShippingProvider == ShippingProviderEnum.Tipax ||
                    store.Shipment != null)
                && (store.Shipment == null || store.Shipment.Status != ShipmentStatusEnum.Delivered || store.Shipment.DeliveredAtUtc == null)),
            CarrierDeliveredAtUtc = order.ProductOrderStores
                .Where(store => !store.Deleted && store.Shipment != null)
                .Max(store => store.Shipment.DeliveredAtUtc)
        };

        private static readonly Func<ProductOrder, ConfirmationWindow> ReadConfirmationWindow = SelectConfirmationWindow.Compile();

        public static DateTime? GetPendingAutoConfirmDate(ProductOrder order)
        {
            if (order.UserReceived != null || !order.IsPaid || order.Deleted || order.CancelledDate != null ||
                order.ProductOrderStatus?.Label != SendLabel || order.ProductOrderState?.Label == CanceledLabel ||
                !order.SentDate.HasValue)
                return null;
            return order.ProductOrderStores == null
                ? AutoConfirmDate(order.SentDate.Value)
                : ReadConfirmationWindow(order).Deadline;
        }

        public static DateTime AutoConfirmDate(DateTime startedAt) => startedAt.AddHours(AutoConfirmAfterHours);

        public static bool AutoConfirmDue(DateTime? startedAt, bool? userReceived, DateTime now) =>
            userReceived == null && startedAt.HasValue && now >= AutoConfirmDate(startedAt.Value);

        public static bool WarnDue(DateTime? startedAt, bool? userReceived, DateTime now) =>
            userReceived == null && startedAt.HasValue &&
            now >= startedAt.Value.AddHours(WarnAfterHours) && now < AutoConfirmDate(startedAt.Value);

        public static string WarnKey(string orderId) => WarnKeyPrefix + orderId;
        public static string AutoKey(string orderId) => "orderauto:" + orderId;
        public static string NotReceivedKey(string orderId) => "ordernotrecv:" + orderId;
    }
}
