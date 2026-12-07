using System;

namespace Entities.Entities;

public sealed class ReservationNoShow
{
    public string Kind { get; set; }
    public long ReserveId { get; set; }
    public DateTime ReserveCreatedAt { get; set; }
    public long AdminUserId { get; set; }
    public DateTime DecidedAt { get; set; }
    public string Reason { get; set; }
    public double RetainedAmount { get; set; }
}
