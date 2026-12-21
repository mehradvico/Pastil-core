using Application.Common.Dto.Result;
using Application.Services.TripSrv.TripSrv;
using Application.Services.TripSrv.TripSrv.Dto;
using System;
using System.Globalization;

namespace Application.Services.TripSrv;

public static class PetResanBookingHours
{
    public const int RequestsClosed = 4603;
    public const int DepartureOutsideHours = 4604;
    private static readonly TimeSpan Opening = TimeSpan.FromHours(9);
    private static readonly TimeSpan Closing = TimeSpan.FromHours(18);

    // The web app sends Tehran wall time. Explicit offsets and UTC must describe the same stored local time.
    public static DateTime ToTehran(DateTime value) => value.Kind == DateTimeKind.Unspecified
        ? value
        : PetResanServiceTripRules.TehranNow(value.ToUniversalTime());

    public static bool IsAllowed(TimeSpan time) => time >= Opening && time < Closing;

    public static PetResanBookingHoursDto GetStatus(DateTime now)
    {
        var local = ToTehran(now);
        var open = IsAllowed(local.TimeOfDay);
        var next = local.Date.AddDays(local.TimeOfDay >= Closing ? 1 : 0).Add(Opening);
        return new("Asia/Tehran", local, Opening.ToString(@"hh\:mm", CultureInfo.InvariantCulture),
            Closing.ToString(@"hh\:mm", CultureInfo.InvariantCulture), open, open ? null : next);
    }

    public static BaseResultDto<T> BookingError<T>(DateTime now, DateTime? scheduledDepartureAt)
    {
        if (scheduledDepartureAt is DateTime departure)
            return DepartureError<T>(departure, "scheduledDepartureAt");

        return IsAllowed(ToTehran(now).TimeOfDay) ? null
            : new(false, Resource.Notification.PetResanRequestsClosed, data: default, code: RequestsClosed);
    }

    public static BaseResultDto<T> DepartureError<T>(DateTime departure, string field) =>
        DepartureError<T>(ToTehran(departure).TimeOfDay, field);

    public static BaseResultDto<T> VenueDepartureError<T>(DateTime departure, DateTime? returnDeparture) =>
        DepartureError<T>(departure, "scheduledDepartureAt")
        ?? (returnDeparture.HasValue ? DepartureError<T>(returnDeparture.Value, "returnDepartureAt") : null);

    private static BaseResultDto<T> DepartureError<T>(TimeSpan time, string field) =>
        IsAllowed(time) ? null
            : new(false, Resource.Notification.PetResanDepartureOutsideHours, field, default, DepartureOutsideHours);

    internal static BaseResultDto<T> NormalizeTripTimes<T>(TripDto dto)
    {
        if (dto.TripStartDateTime is DateTime start)
        {
            dto.TripStartDateTime = ToTehran(start);
            var error = DepartureError<T>(dto.TripStartDateTime.Value.TimeOfDay, "tripStartDateTime");
            if (error != null)
                return error;
        }
        if (dto.ScheduledDepartureAt is not DateTime scheduled)
            return null;
        dto.ScheduledDepartureAt = ToTehran(scheduled);
        dto.TripStartDateTime ??= dto.ScheduledDepartureAt;
        return DepartureError<T>(dto.ScheduledDepartureAt.Value.TimeOfDay, "scheduledDepartureAt");
    }

    public static BaseResultDto<T> ScheduleError<T>(string time, string returnTime, int index)
    {
        if (!TimeSpan.TryParseExact(time, @"hh\:mm", CultureInfo.InvariantCulture, out var departure))
            return new(false, Resource.Notification.InvalidTimeFormat, data: default);
        var error = DepartureError<T>(departure, $"schedules[{index}].time");
        if (error != null || string.IsNullOrWhiteSpace(returnTime))
            return error;
        if (!TimeSpan.TryParseExact(returnTime, @"hh\:mm", CultureInfo.InvariantCulture, out var back))
            return new(false, Resource.Notification.InvalidTimeFormat, data: default);
        var returnError = DepartureError<T>(back, $"schedules[{index}].returnTime");
        if (returnError != null || back > departure)
            return returnError;
        return new(false, Resource.Notification.PetResanServiceReturnTimeMustBeAfterDeparture, data: default);
    }
}
