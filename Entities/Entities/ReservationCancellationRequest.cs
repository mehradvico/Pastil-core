using Entities.Entities.CommonField;
using System;

namespace Entities.Entities;

public class ReservationCancellationRequest : Id_Field
{
    public string Kind { get; set; }
    public long ReserveId { get; set; }
    public long SourceVenueId { get; set; }
    public long ProviderUserId { get; set; }
    public string Status { get; set; } = "pending";
    public string Reason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? DecidedAt { get; set; }
    public long? DecidedByUserId { get; set; }
    public string DecisionReason { get; set; }
}
