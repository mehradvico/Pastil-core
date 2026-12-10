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
        public DateTimeOffset? WaitingEndedAt { get; init; }
        public double? WaitingUnitPrice { get; init; }
        public double? WaitingPrice { get; init; }

        internal static string GetVenueType(Trip trip) => trip.ClinicReserveId.HasValue ? "clinic"
            : trip.GroomerReserveId.HasValue ? "groomer"
            : trip.CoachReserveId.HasValue ? "coach" : null;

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

            return new TripVenueHandoffVDto
            {
                VenueType = venueType,
                Stage = stage,
                WaitingStartedAt = trip.VenueWaitingStartedAt,
                WaitingEndedAt = trip.VenueWaitingEndedAt,
                WaitingUnitPrice = trip.VenueWaitingUnitPrice,
                WaitingPrice = trip.VenueWaitingPrice
            };
        }
    }
}
