using System;

namespace Entities.Entities
{
    public class ReservationAutomationSetting
    {
        public long Id { get; set; }
        public bool Enabled { get; set; }
        public DateTime ActivatedAt { get; set; }
        public long? PrimaryAdminId { get; set; }
        public long? BackupAdminId { get; set; }
    }

    public class ReservationAutomationRule
    {
        public long Id { get; set; }
        public string Service { get; set; }
        public string Scenario { get; set; }
        public int InitialMinutes { get; set; }
        public int ReminderMinutes { get; set; }
        public int AdminMinutes { get; set; }
        public int BackupMinutes { get; set; }
        public bool Enabled { get; set; }
    }

    public class ReservationAutomationFact
    {
        public long Id { get; set; }
        public string Kind { get; set; }
        public long ReserveId { get; set; }
        public string Revision { get; set; }
        public DateTime? ReadyAt { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? ProviderArrivedAt { get; set; }
        public DateTime? ContactAttemptAt { get; set; }
        public DateTime? NoShowReportedAt { get; set; }
        public DateTime? CustomerCompletedAt { get; set; }
        public DateTime? AmountConfirmedAt { get; set; }
        public DateTime? AmountRejectedAt { get; set; }
        public decimal? ReviewedFinalAmount { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public string AmountDisputeReason { get; set; }
        public DateTime? HandoverAt { get; set; }
        public DateTime? DisputedAt { get; set; }
        public DateTime? ResolvedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class ReservationAutomationCase
    {
        public long Id { get; set; }
        public string Kind { get; set; }
        public long ReserveId { get; set; }
        public string Revision { get; set; }
        public string Scenario { get; set; }
        public DateTime AnchorAt { get; set; }
        public DateTime LastSeenAt { get; set; }
        public DateTime? ClosedAt { get; set; }
        public DateTime? AcknowledgedAt { get; set; }
        public long? PrimaryAdminId { get; set; }
        public long? BackupAdminId { get; set; }
    }

    public class ReservationAutomationDelivery
    {
        public long Id { get; set; }
        public long CaseId { get; set; }
        public int Stage { get; set; }
        public long UserId { get; set; }
        public string Channel { get; set; }
        public string Label { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? AttemptedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public string Error { get; set; }
        public long? SmsId { get; set; }
        public long? PushNotificationId { get; set; }
    }

}
