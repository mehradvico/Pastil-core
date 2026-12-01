using System;

namespace Entities.Entities;

/// <summary>Consented opaque SDK context frozen on one owned payment attempt; never a paid-event assertion.</summary>
public class PaymentAnalyticsContext
{
    public long PaymentId { get; set; }
    public string AnonymousId { get; set; }
    public string SessionId { get; set; }
    public byte Consent { get; set; }
    public DateTime ObservedAtUtc { get; set; }
    public DateTime CapturedAtUtc { get; set; }
    public Payment Payment { get; set; }
}
