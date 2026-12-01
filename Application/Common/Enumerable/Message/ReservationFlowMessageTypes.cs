// Canonical labels only. Old templates keep their own token contracts and venue-specific selection.
// Repository-only prior templates must be registered before sending; no scheduler is wired here.
namespace Application.Common.Enumerable.Message
{
    public static class ReservationFlowMessageTypes
    {
        public const MessageTypeEnum ProviderAcceptAdmin = MessageTypeEnum.ReserveFlowProviderAcceptAdmin;
        public const MessageTypeEnum ProviderAcceptBackup = MessageTypeEnum.ReserveFlowProviderAcceptBackup;
        public const MessageTypeEnum TimeMissingInitial = MessageTypeEnum.ReserveFlowTimeMissingInitial;
        public const MessageTypeEnum TimeMissingAdmin = MessageTypeEnum.ReserveFlowTimeMissingAdmin;
        public const MessageTypeEnum CustomerTimeInitial = MessageTypeEnum.ReserveFlowCustomerTimeInitial;
        public const MessageTypeEnum CustomerTimeAdmin = MessageTypeEnum.ReserveFlowCustomerTimeAdmin;
        public const MessageTypeEnum PaymentAdmin = MessageTypeEnum.ReserveFlowPaymentAdmin;
        public const MessageTypeEnum ProviderReadyInitial = MessageTypeEnum.ReserveFlowProviderReadyInitial;
        public const MessageTypeEnum ProviderReadyAdmin = MessageTypeEnum.ReserveFlowProviderReadyAdmin;
        public const MessageTypeEnum ProviderStartInitial = MessageTypeEnum.ReserveFlowProviderStartInitial;
        public const MessageTypeEnum ProviderStartAdmin = MessageTypeEnum.ReserveFlowProviderStartAdmin;
        public const MessageTypeEnum ProviderCompleteAdmin = MessageTypeEnum.ReserveFlowProviderCompleteAdmin;
        public const MessageTypeEnum CustomerCompleteInitial = MessageTypeEnum.ReserveFlowCustomerCompleteInitial;
        public const MessageTypeEnum CustomerCompleteAdmin = MessageTypeEnum.ReserveFlowCustomerCompleteAdmin;
        public const MessageTypeEnum ProviderDeclineInitial = MessageTypeEnum.ReserveFlowProviderDeclineInitial;
        public const MessageTypeEnum CustomerNoShowInitial = MessageTypeEnum.ReserveFlowCustomerNoShowInitial;
        public const MessageTypeEnum CustomerNoShowAdmin = MessageTypeEnum.ReserveFlowCustomerNoShowAdmin;
        public const MessageTypeEnum CancelReviewInitial = MessageTypeEnum.ReserveFlowCancelReviewInitial;
        public const MessageTypeEnum RefundInitial = MessageTypeEnum.ReserveFlowRefundInitial;
        public const MessageTypeEnum DisputeInitial = MessageTypeEnum.ReserveFlowDisputeInitial;
        public const MessageTypeEnum BoardingHandoverInitial = MessageTypeEnum.ReserveFlowBoardingHandoverInitial;
        public const MessageTypeEnum BoardingHandoverAdmin = MessageTypeEnum.ReserveFlowBoardingHandoverAdmin;
        public const MessageTypeEnum NoticeTimeConfirmedProvider = MessageTypeEnum.ReserveFlowNoticeTimeConfirmedProvider;
        public const MessageTypeEnum NoticeTimeConfirmedCustomer = MessageTypeEnum.ReserveFlowNoticeTimeConfirmedCustomer;
        public const MessageTypeEnum NoticeDayBeforeProvider = MessageTypeEnum.ReserveFlowNoticeDayBeforeProvider;
        public const MessageTypeEnum NoticeTwoHoursProvider = MessageTypeEnum.ReserveFlowNoticeTwoHoursProvider;
        public const MessageTypeEnum NoticeTwoHoursCustomer = MessageTypeEnum.ReserveFlowNoticeTwoHoursCustomer;
        public const MessageTypeEnum NoticePaymentSuccess = MessageTypeEnum.ReserveFlowNoticePaymentSuccess;
        public const MessageTypeEnum NoticeServiceStarted = MessageTypeEnum.ReserveFlowNoticeServiceStarted;
        public const MessageTypeEnum NoticeDisputeReceived = MessageTypeEnum.ReserveFlowNoticeDisputeReceived;
        public const MessageTypeEnum NoticeResolvedCustomer = MessageTypeEnum.ReserveFlowNoticeResolvedCustomer;
    }
}
