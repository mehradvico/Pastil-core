using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    /// <summary>A reservation refund obligation; no spendable wallet credit exists until approval.</summary>
    public class ReservationRefundRequest : Id_Field
    {
        public string Kind { get; set; }
        public long ReserveId { get; set; }
        public long UserId { get; set; }
        public double Amount { get; set; }
        public string SourceKey { get; set; }
        public string Reason { get; set; }
        public string Status { get; set; } = "pending";
        public DateTime CreatedAt { get; set; }
        public DateTime? DueAt { get; set; }
        public DateTime? DecidedAt { get; set; }
        public long? DecidedByUserId { get; set; }
        public string DecisionNote { get; set; }
        public long? WalletId { get; set; }
        public DateTime? NoticeNotifiedAt { get; set; }
    }
}
