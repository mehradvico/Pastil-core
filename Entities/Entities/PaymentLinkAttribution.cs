using System;

namespace Entities.Entities;

/// <summary>Public marketing source frozen at payment creation. Does not store visitor identity.</summary>
public class PaymentLinkAttribution
{
    public long PaymentId { get; set; }
    public string VendorKind { get; set; }
    public long VendorId { get; set; }
    public Guid LinkId { get; set; }
    public DateTime CapturedAtUtc { get; set; }
    public Payment Payment { get; set; }
}
