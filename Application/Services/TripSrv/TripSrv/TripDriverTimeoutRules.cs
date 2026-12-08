using System;

namespace Application.Services.TripSrv.TripSrv
{
    public static class TripDriverTimeoutRules
    {
        public static readonly TimeSpan AdminNoticeDelay = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan CancelAfterRequest = TimeSpan.FromMinutes(30);
        public static readonly TimeSpan CancelBeforeDeparture = TimeSpan.FromMinutes(30);

        public static bool IsInstant(DateTime? scheduledDepartureAt, long? serviceScheduleId) =>
            !scheduledDepartureAt.HasValue && serviceScheduleId == null;

        public static DateTime? Departure(DateTime? scheduledDepartureAt, long? serviceScheduleId, DateTime? tripStartDateTime) =>
            IsInstant(scheduledDepartureAt, serviceScheduleId) ? null : scheduledDepartureAt ?? tripStartDateTime;

        public static DateTime CancelAt(DateTime createDate, DateTime? departure)
        {
            var afterRequest = createDate + CancelAfterRequest;
            if (!departure.HasValue)
                return afterRequest;
            var beforeDeparture = departure.Value - CancelBeforeDeparture;
            return beforeDeparture > afterRequest ? beforeDeparture : afterRequest;
        }
    }
}
