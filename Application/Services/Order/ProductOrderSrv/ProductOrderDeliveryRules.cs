using Application.Common.Enumerable;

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
                || (receiptAsked && (statusLabel == ProductOrderStatusEnum.ProductOrderStatus_Insert.ToString() || statusLabel == ProductOrderStatusEnum.ProductOrderStatus_Proccess.ToString()));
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

        public const int AutoConfirmAfterDays = 7;
        public const int WarnAfterDays = 5;

        public static System.DateTime AutoConfirmDate(System.DateTime sentDate) => sentDate.AddDays(AutoConfirmAfterDays);

        public static bool AutoConfirmDue(System.DateTime? sentDate, bool? userReceived, System.DateTime now) =>
            userReceived == null && sentDate.HasValue && now >= AutoConfirmDate(sentDate.Value);

        public static bool WarnDue(System.DateTime? sentDate, bool? userReceived, System.DateTime now) =>
            userReceived == null && sentDate.HasValue &&
            now >= sentDate.Value.AddDays(WarnAfterDays) && now < AutoConfirmDate(sentDate.Value);

        public static string WarnKey(string orderId) => "orderwarn:" + orderId;
        public static string AutoKey(string orderId) => "orderauto:" + orderId;
        public static string NotReceivedKey(string orderId) => "ordernotrecv:" + orderId;
    }
}
