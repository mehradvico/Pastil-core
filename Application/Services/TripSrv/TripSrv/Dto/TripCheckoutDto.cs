using Application.Common.Dto.LocationPoint;
using System;
using System.ComponentModel.DataAnnotations;

namespace Application.Services.TripSrv.TripSrv.Dto;

public sealed record TripBookingRequest
{
    public PointDto Origin { get; init; }
    public PointDto Destination { get; init; }
    public PointDto SecondDestination { get; init; }
    public string FromAddress { get; init; }
    public string ToAddress { get; init; }
    public string UserDetail { get; init; }
    public DateTime? ScheduledDepartureAt { get; init; }
    public bool OwnerRidesAlong { get; init; }
    public long? VehicleTypeId { get; init; }
    public long? PreviousTripId { get; init; }
    public long[] UserPetIds { get; init; }
}

public sealed record TripExtraSelection
{
    public long[] TripOptionIds { get; init; }
    public long? TripStopId { get; init; }
    [Range(0, int.MaxValue)] public int? StopMinutes { get; init; }
    public bool RoundTrip { get; init; }
}

public sealed record TripCheckoutRequest
{
    public TripBookingRequest Booking { get; init; }
    public long? TripId { get; init; }
    public TripExtraSelection Extras { get; init; }
    public bool FromWallet { get; init; }
    public string RebateCode { get; init; }
}

public sealed record TripCheckoutStartRequest
{
    public Guid CheckoutId { get; init; }
    [Required] public TripCheckoutRequest Selection { get; init; }
    [Required] public double? ExpectedGrossAmount { get; init; }
    [Required] public double? ExpectedAmount { get; init; }
    [Required] public double? ExpectedWalletAmount { get; init; }
    public int? ExpectedTripRevision { get; init; }
    public long? MerchantId { get; init; }
}

public sealed record TripCheckoutQuote(long? TripId, int? TripRevision, double CurrentTripPrice,
    double NewTripPrice, double GrossAmount, double RebateAmount, double WalletAmount, double Amount);

public sealed record TripCheckoutStatus(Guid CheckoutId, long PaymentId, string PaymentCode, string Status,
    long? TripId, double GrossAmount, double WalletAmount, double RebateAmount, double Amount,
    string PaymentUrl, bool PaymentIsLink);

public sealed record TripCheckoutDraft(TripBookingRequest Booking, long? TripId, int? TripRevision,
    TripExtraSelection Extras, double CurrentTripPrice, double GrossAmount, string RequestFingerprint);
