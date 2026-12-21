using System;

namespace Application.Services.TripSrv.TripSrv.Dto;

public sealed record PetResanBookingHoursDto(
    string TimeZone, DateTime TehranNow, string OpensAt, string ClosesAt,
    bool IsOpen, DateTime? NextOpeningAt);
