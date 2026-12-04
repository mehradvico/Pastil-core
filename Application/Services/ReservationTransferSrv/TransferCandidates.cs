using Application.Common.Dto.Result;
using Application.Services.Order.ShippingSrv;
using Entities.Entities.ClinicField;
using Entities.Entities.CoachField;
using Entities.Entities.GroomerField;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationTransferSrv;

public sealed partial class ReservationTransferService
{
    public Task<BaseResultDto<TransferCandidates>> CandidatesAsync(string kind, long id, DateTime? start, DateTime? end, CancellationToken ct) =>
        RunAsync(async () =>
        {
            var source = await SourceAsync(kind, id, ct);
            var requested = start ?? source.Start;
            var originalId = await _db.ReservationTransfers.Where(x => x.Kind == kind && x.ReserveId == id).OrderBy(x => x.Id)
                .Select(x => (long?)x.FromVenueId).FirstOrDefaultAsync(ct) ?? source.VenueId;
            var venues = await VenueQuery(kind).ToListAsync(ct);
            var origin = venues.SingleOrDefault(v => v.Id == originalId)?.Location;
            var previous = venues.SingleOrDefault(v => v.Id == source.VenueId)?.Location;
            var customer = await CustomerLocationAsync(kind, source, ct);
            var choices = new List<TransferVenue>();
            var assists = source.Packages.Select(p => p.AssistanceId).Distinct().ToList();
            var catalog = await CatalogAsync(kind, assists, ct);
            var extras = source.Extras.Count == 0 ? null : (await _db.ReserveExtraPackages.AsNoTracking()
                .Where(e => e.Kind == kind && e.Active).OrderBy(e => e.Id)
                .Select(e => new { e.VenueId, Item = new TransferExtra(e.Id, e.Name, e.Price) }).ToListAsync(ct))
                .ToLookup(e => e.VenueId, e => e.Item);
            foreach (var venue in venues.Where(v => v.Active && v.Id != source.VenueId && v.OwnerId > 0))
            {
                var extraOptions = extras?[venue.Id].ToList() ?? new List<TransferExtra>();
                var options = catalog[venue.Id].Select(p =>
                    new TransferOption(p.Id, p.Name, p.AssistanceId, p.Price, null, null)).ToList();
                var point = ValidLocation(venue.Location) ? venue.Location : null;
                choices.Add(new(venue.Id, venue.Name, DistanceKm(origin, point), options, extraOptions,
                    venue.Address, point?.Y, point?.X, DistanceKm(customer.Point, point), DistanceKm(previous, point)));
            }
            var requestedEnd = end ?? (requested + (source.End - source.Start));
            return new TransferCandidates(requested, requestedEnd, source.Packages,
                choices.OrderBy(x => x.DistanceKm ?? double.MaxValue).ThenBy(x => x.Name).ThenBy(x => x.Id).ToList(), source.Extras, customer.Source);
        });

    private static bool ValidLocation(Point point) => point != null && !point.IsEmpty &&
        point.Y is >= -90 and <= 90 && point.X is >= -180 and <= 180 && (point.X != 0 || point.Y != 0);

    private static double? DistanceKm(Point from, Point to) => ValidLocation(from) && ValidLocation(to)
        ? Math.Round(ShippingGeoRules.DistanceKm(from.Y, from.X, to.Y, to.X), 3) : null;

    private async Task<(Point Point, string Source)> CustomerLocationAsync(string kind, Source source, CancellationToken ct)
    {
        var addresses = _db.Addresses.AsNoTracking().Where(a => a.UserId == source.Row.BookerId);
        var addressId = source.Row switch
        {
            ClinicReserve clinic => clinic.AddressId,
            CoachReserve coach => coach.AddressId,
            GroomerReserve groomer => groomer.AddressId,
            _ => null
        };
        if (addressId.HasValue)
        {
            var booked = await addresses.Where(a => a.Id == addressId).Select(a => a.Location).FirstOrDefaultAsync(ct);
            if (ValidLocation(booked)) return (booked, "reservationAddress");
        }
        var pickup = await LinkedTrips(kind, source.Row.Id).AsNoTracking()
            .Where(t => t.UserId == source.Row.BookerId && !t.IsReturnLeg && t.PreviousTripId == null && t.Origin != null)
            .OrderByDescending(t => t.Id).Select(t => t.Origin).FirstOrDefaultAsync(ct);
        if (ValidLocation(pickup)) return (pickup, "tripOrigin");

        var current = await _db.UserCurrentLocations.AsNoTracking().Where(l => l.UserId == source.Row.BookerId)
            .OrderByDescending(l => l.LastUpdateDate).Select(l => l.Location).FirstOrDefaultAsync(ct);
        if (ValidLocation(current)) return (current, "savedLocation");
        var selected = await addresses.Where(a => !a.Deleted && a.IsSelected).OrderByDescending(a => a.Id)
            .Select(a => a.Location).FirstOrDefaultAsync(ct);
        return ValidLocation(selected) ? (selected, "selectedAddress") : (null, null);
    }

    private record CatalogPackage(long VenueId, long Id, string Name, long AssistanceId, double Price);

    private async Task<ILookup<long, CatalogPackage>> CatalogAsync(string kind, List<long> assists, CancellationToken ct)
    {
        var rows = kind switch
        {
            "clinic" => await _db.ClinicServicePackages.AsNoTracking().Where(x =>
                assists.Contains(x.ClinicService.AssistanceId) && x.Active && !x.Deleted && x.ClinicService.Active &&
                !x.ClinicService.Deleted && x.ClinicService.Approved).OrderBy(x => x.Id)
                .Select(x => new CatalogPackage(x.ClinicService.ClinicId, x.Id, x.Name, x.ClinicService.AssistanceId, x.Price)).ToListAsync(ct),
            "coach" => await _db.CoachServicePackages.AsNoTracking().Where(x =>
                assists.Contains(x.CoachService.AssistanceId) && x.Active && !x.Deleted && x.CoachService.Active &&
                !x.CoachService.Deleted && x.CoachService.Approved).OrderBy(x => x.Id)
                .Select(x => new CatalogPackage(x.CoachService.CoachId, x.Id, x.Name, x.CoachService.AssistanceId, x.Price)).ToListAsync(ct),
            "groomer" => await _db.GroomerServicePackages.AsNoTracking().Where(x =>
                assists.Contains(x.GroomerService.AssistanceId) && x.Active && !x.Deleted && x.GroomerService.Active &&
                !x.GroomerService.Deleted && x.GroomerService.Approved).OrderBy(x => x.Id)
                .Select(x => new CatalogPackage(x.GroomerService.GroomerId, x.Id, x.Name, x.GroomerService.AssistanceId, x.Price)).ToListAsync(ct),
            "school" => await _db.SchoolCourses.AsNoTracking().Where(x => x.Active && !x.Deleted)
                .OrderBy(x => x.Id).Select(x => new CatalogPackage(x.SchoolId, x.Id, x.Name, 0, x.Price)).ToListAsync(ct),
            _ => new List<CatalogPackage>()
        };
        return rows.ToLookup(p => p.VenueId);
    }
}
