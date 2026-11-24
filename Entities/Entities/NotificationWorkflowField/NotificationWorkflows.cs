using Entities.Entities.CommonField;
using System;

namespace Entities.Entities.NotificationWorkflowField
{
    public class CoachTrainingSession : Id_Field
    {
        public long CoachReserveId { get; set; }
        public int SessionNumber { get; set; }
        public DateTime ScheduledAt { get; set; }
        public DateTime? CompletedAtUtc { get; set; }
        public bool Cancelled { get; set; }
        public long RecordedByUserId { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    public enum PansionStayEventKind { Arrival = 1, DailyReport = 2 }
    public class PansionStayEvent : Id_Field
    {
        public long PansionReserveId { get; set; }
        public PansionStayEventKind Kind { get; set; }
        public DateTime ReportDate { get; set; }
        public string Text { get; set; }
        public long? PictureId { get; set; }
        public long RecordedByUserId { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    public class OrderDeliveryResolution : Id_Field
    {
        public string ProductOrderId { get; set; }
        public DateTime ReportedAt { get; set; }
        public string Result { get; set; }
        public long ResolvedByAdminId { get; set; }
        public DateTime ResolvedAtUtc { get; set; }
    }

    public enum NotificationCampaignKind { BoardingHoliday = 1, SeasonalHealth = 2 }
    public class NotificationCampaign : Id_Field
    {
        public NotificationCampaignKind Kind { get; set; }
        public string DeduplicationKey { get; set; }
        public string Title { get; set; }
        public string Body { get; set; }
        public DateTime StartsAtUtc { get; set; }
        public DateTime EndsAtUtc { get; set; }
        public DateTime? HolidayFrom { get; set; }
        public DateTime? HolidayTo { get; set; }
        public long? PetTypeId { get; set; }
        public bool Active { get; set; }
        public long CreatedByAdminId { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime? ApprovedAtUtc { get; set; }
        public long? ApprovedByAdminId { get; set; }
    }
}
