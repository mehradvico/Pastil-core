using System;

namespace Application.Services.ReservationAutomationSrv
{
    public sealed record ReservationAutomationSnapshot(
        string Kind, long ReserveId, string ReserveCode, string Service, long CustomerId, long? ProviderId,
        string Name, string CustomerName, string ProviderName, string Pet,
        DateTime CreatedAt, DateTime? PaidAt, DateTime? StartAt, DateTime? EndAt,
        DateTime? DecisionAt, DateTime? DoneAt, DateTime? CancelledAt,
        int Decision, bool IsPaid, bool IsCancelled, string Revision)
    {
        public DateTime? NativeStartedAt { get; init; }
        public DateTime? NativeHandoverAt { get; init; }
        public DateTime? ScheduleChangedAt { get; init; }
        public DateTime? ApprovalDeadline { get; init; }
        public double? FinalAmount { get; init; }
    }
}

