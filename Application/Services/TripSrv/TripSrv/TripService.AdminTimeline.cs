using Application.Common.Enumerable.Code;
using Application.Services.Setting.NoticeSrv;
using Application.Services.TripSrv.TripSrv.Dto;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.TripSrv.TripSrv
{
    public partial class TripService
    {
        private static readonly Dictionary<string, string> ProgressNoticeKinds = new()
        {
            [NoticeTypeLabels.TripDriverAccepted] = "driverAssigned",
            [NoticeTypeLabels.TripArrivedOrigin] = "arrivedOrigin",
            [NoticeTypeLabels.TripPetPickedUp] = "pickedUpPet",
            [NoticeTypeLabels.TripArrivedDestination] = "arrivedDestination",
            [NoticeTypeLabels.TripVenueDropOff] = "droppedOffAtVenue",
            [NoticeTypeLabels.TripVenuePickedUp] = "pickedUpFromVenue",
            [NoticeTypeLabels.TripPetDeliveredToCustomer] = "deliveredToCustomer",
            [NoticeTypeLabels.TripDriverCanceled] = "canceled",
            [NoticeTypeLabels.TripCancelledByUser] = "canceled"
        };

        private TripProgressEvent RecordTripProgress(long tripId, string kind, bool isReturnLeg, DateTimeOffset occurredAt)
        {
            var item = new TripProgressEvent
            {
                TripId = tripId,
                Kind = kind,
                IsReturnLeg = isReturnLeg,
                OccurredAt = occurredAt
            };
            _context.Set<TripProgressEvent>().Add(item);
            return item;
        }

        private async Task<IReadOnlyList<TripProgressEventVDto>> GetAdminTimelineAsync(Trip trip)
        {
            var events = await _context.Set<TripProgressEvent>().AsNoTracking()
                .Where(item => item.TripId == trip.Id)
                .OrderBy(item => item.OccurredAt).ThenBy(item => item.Id)
                .Select(item => new TripProgressEventVDto(item.Kind, item.IsReturnLeg, item.OccurredAt))
                .ToListAsync();

            var legacyLabels = ProgressNoticeKinds.Keys.ToArray();
            var notices = _context.Notices.AsNoTracking()
                .Where(item => item.ReferenceType == "Trip" && item.ReferenceId == trip.Id &&
                    legacyLabels.Contains(item.NoticeType.Label));
            if (events.Count > 0)
            {
                var firstRecordedAtUtc = events[0].OccurredAt.UtcDateTime;
                notices = notices.Where(item => item.CreateDateUtc < firstRecordedAtUtc);
            }
            var legacy = await notices.OrderBy(item => item.CreateDateUtc).ThenBy(item => item.Id)
                .Select(item => new { item.NoticeType.Label, item.DeduplicationKey, item.CreateDateUtc })
                .ToListAsync();

            foreach (var item in legacy)
            {
                var isReturnLeg = item.DeduplicationKey?.EndsWith(":return", StringComparison.Ordinal) == true;
                var kind = ProgressNoticeKinds[item.Label];
                if ((kind == "droppedOffAtVenue" && trip.VenueWaitingStartedAt.HasValue) ||
                    (kind == "pickedUpFromVenue" && trip.VenueWaitingEndedAt.HasValue))
                    continue;

                events.Add(new TripProgressEventVDto(kind, isReturnLeg,
                    new DateTimeOffset(DateTime.SpecifyKind(item.CreateDateUtc, DateTimeKind.Utc))));
            }

            AddStoredTime("droppedOffAtVenue", false, trip.VenueWaitingStartedAt);
            AddStoredTime("pickedUpFromVenue", true, trip.VenueWaitingEndedAt);
            if (trip.ProgressUpdateDate is DateTime updatedAt)
            {
                if (trip.TripStatusId == (long)TripStatusEnum.TripStatus_Canceled)
                    AddStoredTime("canceled", trip.IsReturnLeg, new DateTimeOffset(updatedAt));
                if (trip.TripStatusId == (long)TripStatusEnum.TripStatus_Compeleted &&
                    !events.Any(item => item.IsReturnLeg == trip.IsReturnLeg &&
                        item.Kind is "arrivedDestination" or "deliveredToCustomer" or "completedByAdmin"))
                    AddStoredTime("completed", trip.IsReturnLeg, new DateTimeOffset(updatedAt));
            }

            return events.OrderBy(item => item.OccurredAt).ToList();

            void AddStoredTime(string kind, bool isReturnLeg, DateTimeOffset? timestamp)
            {
                if (timestamp.HasValue && !events.Any(item => item.Kind == kind && item.IsReturnLeg == isReturnLeg))
                    events.Add(new TripProgressEventVDto(kind, isReturnLeg, timestamp.Value));
            }
        }
    }
}
