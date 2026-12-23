using Application.Common.Dto.LocationPoint;
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Application.Services.TripSrv.TripSrv.Dto;

public record VenuePetResanRequest
{
    public PointDto Origin { get; init; }
    public PointDto Destination { get; init; }
    public string FromAddress { get; init; }
    public string ToAddress { get; init; }
    public int ScheduledLeadMinutes { get; init; }
    public bool OwnerRidesAlong { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? RoundTrip { get; init; }
    public string DropOffTime { get; init; }
    public List<long> TripOptionIds { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<long> UserPetIds { get; init; }
}

public record VenuePetResanDraft(
    VenuePetResanRequest Request, DateTime AppointmentAt, DateTime DepartureAt, long UserPetId, double Price,
    double WalletPrice = 0, bool PlatformFunded = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RoundTrip = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? EstimatedWaitingMinutes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? WaitingUnitPrice = null)
{
    [JsonIgnore]
    public double PayablePrice => PlatformFunded ? 0 : EstimatedTripPrice;

    [JsonIgnore]
    public double EstimatedTripPrice => Price + EstimatedWaitingPrice.GetValueOrDefault();

    [JsonIgnore]
    public double? EstimatedWaitingPrice => EstimatedWaitingMinutes is int minutes
        ? VenueTripWaiting.CalculatePrice(minutes, WaitingUnitPrice.GetValueOrDefault())
        : null;
}

public sealed record VenuePetResanPriceVDto(
    double Price,
    double PaymentPrice,
    bool RoundTrip,
    bool PlatformFunded,
    DateTime ScheduledDepartureAt,
    int? EstimatedWaitingMinutes,
    double? WaitingUnitPrice,
    double? EstimatedWaitingPrice);
