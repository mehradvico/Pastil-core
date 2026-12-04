using Entities.Entities.CommonField;
using System;

namespace Entities.Entities;

public class ReservationTransfer : Id_Field
{
    public string Kind { get; set; }
    public long ReserveId { get; set; }
    public long FromVenueId { get; set; }
    public long ToVenueId { get; set; }
    public long AdminId { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Reason { get; set; }
    public string PreviewToken { get; set; }
    public long? SourceRebateId { get; set; }
    public string SourceJson { get; set; }
    public string DestinationJson { get; set; }
    public string PreviewJson { get; set; }
}
