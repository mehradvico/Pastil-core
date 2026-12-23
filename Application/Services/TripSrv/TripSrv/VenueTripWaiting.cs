using Application.Common.Enumerable;
using Entities.Entities;
using System;

namespace Application.Services.TripSrv.TripSrv;

internal static class VenueTripWaiting
{
    internal static PaymentCallbackTypeEnum? GetReservationType(Trip trip) =>
        trip.ClinicReserveId.HasValue ? PaymentCallbackTypeEnum.ClinicReserve
        : trip.GroomerReserveId.HasValue ? PaymentCallbackTypeEnum.GroomerReserve
        : trip.CoachReserveId.HasValue ? PaymentCallbackTypeEnum.CoachReserve
        : null;

    internal static int? FixedMinutes(PaymentCallbackTypeEnum? type) => type switch
    {
        PaymentCallbackTypeEnum.GroomerReserve => 180,
        PaymentCallbackTypeEnum.ClinicReserve or PaymentCallbackTypeEnum.CoachReserve => 60,
        _ => null
    };

    internal static int? EstimateMinutes(PaymentCallbackTypeEnum type, DateTime appointmentAt, DateTime appointmentEnd)
    {
        if (type == PaymentCallbackTypeEnum.CoachReserve && appointmentEnd.Date > appointmentAt.Date)
            return null;

        return FixedMinutes(type);
    }

    internal static double CalculatePrice(double minutes, double unitPrice) =>
        Math.Ceiling(minutes / 5d) * unitPrice;

    internal static double? EstimatedPrice(Trip trip) => trip.VenueEstimatedWaitingMinutes is int minutes
        ? CalculatePrice(minutes, trip.VenueWaitingUnitPrice.GetValueOrDefault())
        : null;

    internal static double PendingEstimate(Trip trip) =>
        trip.VenueWaitingEndedAt.HasValue ? 0 : EstimatedPrice(trip).GetValueOrDefault();
}
