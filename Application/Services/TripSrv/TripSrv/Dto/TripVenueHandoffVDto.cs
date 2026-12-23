using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Entities.Entities;
using System;

namespace Application.Services.TripSrv.TripSrv.Dto
{
    public sealed class TripVenueHandoffVDto
    {
        public string VenueType { get; init; }
        public string Stage { get; init; }
        public DateTimeOffset? WaitingStartedAt { get; init; }
        public int? EstimatedWaitingMinutes { get; init; }
        public double? EstimatedWaitingPrice { get; init; }
        public double? EstimatedTripPrice { get; init; }
        public DateTimeOffset? PlannedPickupAt { get; init; }
        public DateTimeOffset? WaitingEndedAt { get; init; }
        public double? WaitingUnitPrice { get; init; }
        public double? WaitingPrice { get; init; }
        public double? WaitingPriceDifference => WaitingPrice - EstimatedWaitingPrice;

        internal static string GetVenueType(Trip trip) => VenueTripWaiting.GetReservationType(trip) switch
        {
            PaymentCallbackTypeEnum.ClinicReserve => "clinic",
            PaymentCallbackTypeEnum.GroomerReserve => "groomer",
            PaymentCallbackTypeEnum.CoachReserve => "coach",
            _ => null
        };

        internal static TripVenueHandoffVDto FromTrip(Trip trip)
        {
            var venueType = GetVenueType(trip);
            if (!trip.RoundTrip || !trip.PlatformFunded || venueType == null ||
                (trip.IsReturnLeg && !trip.VenueWaitingStartedAt.HasValue))
                return null;

            var stage = (TripStatusEnum)trip.TripStatusId switch
            {
                TripStatusEnum.TripStatus_Canceled => "canceled",
                TripStatusEnum.TripStatus_Compeleted => trip.DriverNote != null ? "deliveredToCustomer" : "completed",
                _ when trip.VenueWaitingEndedAt.HasValue => "returningToCustomer",
                _ when trip.VenueWaitingStartedAt.HasValue => "waitingForVenuePickup",
                _ => "outbound"
            };

            var estimatedWaitingPrice = VenueTripWaiting.EstimatedPrice(trip);
            return new TripVenueHandoffVDto
            {
                VenueType = venueType,
                Stage = stage,
                WaitingStartedAt = trip.VenueWaitingStartedAt,
                EstimatedWaitingMinutes = trip.VenueEstimatedWaitingMinutes ??
                    (trip.VenueWaitingStartedAt is DateTimeOffset start && trip.VenuePlannedPickupAt is DateTimeOffset pickup
                        ? (int)(pickup - start).TotalMinutes : (int?)null),
                EstimatedWaitingPrice = estimatedWaitingPrice,
                EstimatedTripPrice = estimatedWaitingPrice.HasValue
                    ? trip.Price - trip.VenueWaitingPrice.GetValueOrDefault() + estimatedWaitingPrice.Value
                    : null,
                PlannedPickupAt = trip.VenuePlannedPickupAt,
                WaitingEndedAt = trip.VenueWaitingEndedAt,
                WaitingUnitPrice = trip.VenueWaitingUnitPrice,
                WaitingPrice = trip.VenueWaitingPrice
            };
        }
    }
}
