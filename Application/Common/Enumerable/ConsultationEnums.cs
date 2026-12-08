using System.Collections.Generic;
using System.Linq;

namespace Application.Common.Enumerable
{
    public enum ConsultationPurchaseStatusEnum
    {
        PendingPayment = 1,
        Paid = 2,
        Active = 3,
        Completed = 4,
        Expired = 5,
        Cancelled = 6,
        Refunded = 7
    }

    public static class ConsultationRules
    {
        public const long AssistanceId = 15;
        public static readonly int[] AllowedDurations = { 15, 30, 45, 60, 90 };
        public static readonly int[] AllowedChannels =
        {
            (int)OnlineSessionChannelEnum.Chat,
            (int)OnlineSessionChannelEnum.InAppCall,
            (int)OnlineSessionChannelEnum.VideoCall,
            (int)OnlineSessionChannelEnum.Phone
        };
        public static readonly System.TimeSpan StartDeadlineAfterPayment = System.TimeSpan.FromHours(24);
        public const int ChatResponseDeadlineMinutes = 60;
        public static readonly System.TimeSpan ChatResponseDeadline = System.TimeSpan.FromMinutes(ChatResponseDeadlineMinutes);

        public const int BookingSlotStepMinutes = 15;
        public static readonly System.TimeSpan BookingMinLead = System.TimeSpan.FromMinutes(30);
        public const int BookingMaxDaysAhead = 14;
        public static readonly System.TimeSpan BookingEarlyStart = System.TimeSpan.FromMinutes(10);
        public static readonly System.TimeSpan BookingStartGrace = System.TimeSpan.FromMinutes(15);
        public static readonly System.TimeSpan BookingFreeCancelBefore = System.TimeSpan.FromHours(2);
        public static readonly System.TimeSpan BookingPendingHold = System.TimeSpan.FromMinutes(20);
        public static readonly System.TimeSpan BookingReminderLead = System.TimeSpan.FromMinutes(30);
        public const int BookingMaxCapacity = 20;
    }
}
