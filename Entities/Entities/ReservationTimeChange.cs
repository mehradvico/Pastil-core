using Entities.Entities.CommonField;
using System;

namespace Entities.Entities
{
    public class ReservationTimeChange : Id_Field
    {
        public string Kind { get; set; }
        public long ReserveId { get; set; }
        public DateTime? CurrentStart { get; set; }
        public DateTime ProposedStart { get; set; }
        public long? SlotId { get; set; }
        public string Reason { get; set; }
        public long? ProposedByUserId { get; set; }
        public DateTime RequestedAt { get; set; }
        public string Status { get; set; }
        public DateTime? DecidedAt { get; set; }
    }
}
