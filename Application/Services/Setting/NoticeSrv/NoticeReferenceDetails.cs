using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Application.Common.Interface;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Setting.NoticeSrv;

internal static class NoticeReferenceDetails
{
    internal readonly record struct Reference(string Label, long? Id, Dictionary<string, string> Metadata);

    private sealed record VenueReference(string Kind, long? VenueId, string NameKey, long? ServiceId, Dictionary<string, string> Metadata);
    private sealed record ServiceNames(long Id, long VenueId, string Venue, string Service);
    private sealed record VenueName(long Id, string Name);

    internal static async Task FillMissingAsync(IDataBaseContext context, IEnumerable<Reference> notices)
    {
        var entries = notices.ToList();
        var venues = entries.Select(VenueFor).OfType<VenueReference>().GroupBy(venue => venue.Kind);
        foreach (var group in venues)
        {
            var serviceIds = group.Where(venue => venue.ServiceId > 0 && Missing(venue.Metadata, "serviceName"))
                .Select(venue => venue.ServiceId.Value).Distinct().ToArray();
            if (serviceIds.Length > 0)
            {
                var services = await ServiceQuery(context, group.Key, serviceIds).ToDictionaryAsync(service => service.Id);
                foreach (var venue in group)
                {
                    if (venue.ServiceId is long id && services.TryGetValue(id, out var service) &&
                        (!venue.VenueId.HasValue || venue.VenueId == service.VenueId))
                    {
                        SetIfMissing(venue.Metadata, "serviceName", service.Service);
                        SetIfMissing(venue.Metadata, venue.NameKey, service.Venue);
                    }
                }
            }

            var venueIds = group.Where(venue => venue.VenueId > 0 && Missing(venue.Metadata, venue.NameKey))
                .Select(venue => venue.VenueId.Value).Distinct().ToArray();
            if (venueIds.Length == 0)
                continue;

            var venueNames = await VenueQuery(context, group.Key, venueIds).ToDictionaryAsync(venue => venue.Id, venue => venue.Name);
            foreach (var venue in group)
            {
                if (venue.VenueId is long id && venueNames.TryGetValue(id, out var name))
                    SetIfMissing(venue.Metadata, venue.NameKey, name);
            }
        }

        await FillTripDetailsAsync(context, entries);
    }

    private static VenueReference VenueFor(Reference notice)
    {
        var metadata = notice.Metadata;
        var kind = NoticeDisplayText.Value(metadata, "venueKind")?.Trim().ToLowerInvariant();
        var venueId = ReadId(metadata, "venueId");
        return notice.Label switch
        {
            NoticeTypeLabels.VenueServiceSubmitted when kind is "clinic" or "groomer" or "coach" =>
                new(kind, venueId, "venueName", notice.Id, metadata),
            NoticeTypeLabels.ConsultationPackageSubmitted or NoticeTypeLabels.ConsultationPackageUpdated when kind is "clinic" or "coach" =>
                new(kind, venueId, "venueName", null, metadata),
            NoticeTypeLabels.PansionSubmitted or NoticeTypeLabels.PansionUpdated =>
                new("pansion", notice.Id, "pansionName", null, metadata),
            NoticeTypeLabels.PansionCommentSubmitted =>
                new("pansion", ReadId(metadata, "pansionId"), "pansionName", null, metadata),
            NoticeTypeLabels.StoreSubmitted or NoticeTypeLabels.StoreUpdated =>
                new("store", notice.Id, "storeName", null, metadata),
            NoticeTypeLabels.DriverSubmitted or NoticeTypeLabels.DriverUpdated =>
                new("driver", notice.Id, "driverName", null, metadata),
            NoticeTypeLabels.ClinicSubmitted or NoticeTypeLabels.ClinicUpdated =>
                new("clinic", notice.Id, "venueName", null, metadata),
            NoticeTypeLabels.GroomerSubmitted or NoticeTypeLabels.GroomerUpdated =>
                new("groomer", notice.Id, "venueName", null, metadata),
            NoticeTypeLabels.CoachSubmitted or NoticeTypeLabels.CoachUpdated =>
                new("coach", notice.Id, "venueName", null, metadata),
            NoticeTypeLabels.SchoolSubmitted =>
                new("school", notice.Id, "venueName", null, metadata),
            _ => null
        };
    }

    private static IQueryable<ServiceNames> ServiceQuery(IDataBaseContext db, string venueKind, long[] ids) => venueKind switch
    {
        "clinic" => db.ClinicServices.AsNoTracking().Where(service => ids.Contains(service.Id))
            .Select(service => new ServiceNames(service.Id, service.ClinicId, service.Clinic.Name, service.Assistance.Name)),
        "groomer" => db.GroomerServices.AsNoTracking().Where(service => ids.Contains(service.Id))
            .Select(service => new ServiceNames(service.Id, service.GroomerId, service.Groomer.Name, service.Assistance.Name)),
        "coach" => db.CoachServices.AsNoTracking().Where(service => ids.Contains(service.Id))
            .Select(service => new ServiceNames(service.Id, service.CoachId, service.Coach.Name, service.Assistance.Name)),
        _ => throw new ArgumentOutOfRangeException(nameof(venueKind))
    };

    private static IQueryable<VenueName> VenueQuery(IDataBaseContext db, string venueKind, long[] ids) => venueKind switch
    {
        "clinic" => db.Clinics.AsNoTracking().Where(venue => ids.Contains(venue.Id)).Select(venue => new VenueName(venue.Id, venue.Name)),
        "groomer" => db.Groomers.AsNoTracking().Where(venue => ids.Contains(venue.Id)).Select(venue => new VenueName(venue.Id, venue.Name)),
        "coach" => db.Coaches.AsNoTracking().Where(venue => ids.Contains(venue.Id)).Select(venue => new VenueName(venue.Id, venue.Name)),
        "pansion" => db.Pansions.AsNoTracking().Where(venue => ids.Contains(venue.Id)).Select(venue => new VenueName(venue.Id, venue.Name)),
        "store" => db.Stores.AsNoTracking().Where(venue => ids.Contains(venue.Id)).Select(venue => new VenueName(venue.Id, venue.Name)),
        "school" => db.Schools.AsNoTracking().Where(venue => ids.Contains(venue.Id)).Select(venue => new VenueName(venue.Id, venue.Name)),
        "driver" => db.Drivers.AsNoTracking().Where(venue => ids.Contains(venue.Id)).Select(venue => new VenueName(venue.Id, venue.Name)),
        _ => throw new ArgumentOutOfRangeException(nameof(venueKind))
    };

    private static bool IsHandoff(string label) => label is NoticeTypeLabels.TripVenueDropOff or NoticeTypeLabels.TripVenuePickedUp;

    private static async Task FillTripDetailsAsync(IDataBaseContext context, List<Reference> notices)
    {
        var trips = notices.Where(notice => notice.Id > 0 && (IsHandoff(notice.Label) ||
            notice.Label is NoticeTypeLabels.TripDriverRequested or NoticeTypeLabels.TripCancelledByUser))
            .Where(notice => Missing(notice.Metadata, "reserveCode") || IsHandoff(notice.Label) && Missing(notice.Metadata, "venueName"))
            .ToArray();
        if (trips.Length == 0)
            return;

        var ids = trips.Select(notice => notice.Id.Value).Distinct().ToArray();
        var details = await context.Trips.AsNoTracking().Where(trip => ids.Contains(trip.Id))
            .Select(trip => new
            {
                trip.Id,
                trip.ReserveCode,
                Clinic = trip.ClinicReserve.Clinic.Name,
                Groomer = trip.GroomerReserve.Groomer.Name,
                Coach = trip.CoachReserve.Coach.Name,
                PetName = trip.UserPet.Name
            }).ToDictionaryAsync(trip => trip.Id);

        foreach (var notice in trips)
        {
            if (!details.TryGetValue(notice.Id.Value, out var trip))
                continue;

            SetIfMissing(notice.Metadata, "reserveCode", trip.ReserveCode);
            if (!IsHandoff(notice.Label))
                continue;

            SetIfMissing(notice.Metadata, "petName", trip.PetName);
            SetIfMissing(notice.Metadata, "venueName", trip.Clinic ?? trip.Groomer ?? trip.Coach);
            SetIfMissing(notice.Metadata, "venueKind", trip.Clinic != null ? "clinic" : trip.Groomer != null ? "groomer" : trip.Coach != null ? "coach" : null);
        }
    }

    private static bool Missing(Dictionary<string, string> metadata, string key) => NoticeDisplayText.Value(metadata, key) == null;

    private static void SetIfMissing(Dictionary<string, string> metadata, string key, string value)
    {
        if (!string.IsNullOrWhiteSpace(value) && Missing(metadata, key))
            metadata[key] = value.Trim();
    }

    private static long? ReadId(Dictionary<string, string> metadata, string key) =>
        long.TryParse(NoticeDisplayText.Value(metadata, key), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
}
