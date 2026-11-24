using System;
using System.Collections.Generic;

namespace Application.Services.ReservationReviewSrv
{
    public record ReservationTimelineEntry(string Id, string Type, string Title, string Detail, DateTime OccurredAt, double? Amount = null);
    public record RefundRequestVDto(long Id, double Amount, string Status, string Reason, DateTime CreatedAt, DateTime? DueAt,
        DateTime? DecidedAt, long? DecidedByUserId, string DecisionNote, long? WalletId);
    public class ReservationReviewVDto
    {
        public string Kind { get; set; }
        public long ReserveId { get; set; }
        public string ReservationCode { get; set; }
        public List<RefundRequestVDto> RefundRequests { get; set; }
        public List<ReservationTimelineEntry> Timeline { get; set; }
        public object Invoice { get; set; }
    }
    public class ReservationRefundDecisionDto { public string Note { get; set; } }
}
