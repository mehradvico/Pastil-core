using Application.Services.Order.RebateSrv;
using Entities.Entities.CommonField;
using NetTopologySuite.Geometries;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Application.Services.ReservationTransferSrv;

public sealed class ReservationTransferInput
{
    public long VenueId { get; set; }
    public DateTime? Start { get; set; }
    public DateTime? End { get; set; }
    public List<long> PackageIds { get; set; } = new();
    public List<long> ExtraPackageIds { get; set; } = new();
    public string Reason { get; set; }
    public string PreviewToken { get; set; }
}

public record TransferPackage(long Id, string Name, long AssistanceId, double Price);
public record TransferOption(long Id, string Name, long AssistanceId, double Price, int? Available, DateTime? Start);
public record TransferExtra(long Id, string Name, double Price);
public record TransferVenue(long Id, string Name, double? DistanceKm, List<TransferOption> Options, List<TransferExtra> ExtraOptions,
    string Address, double? Latitude, double? Longitude, double? CustomerDistanceKm, double? PreviousVenueDistanceKm);
public record TransferCandidates(DateTime? Start, DateTime? End, List<TransferPackage> SourcePackages, List<TransferVenue> Venues,
    IReadOnlyList<TransferExtra> SourceExtras, string CustomerLocationSource);
public record TransferPreview(long VenueId, string VenueName, DateTime? Start, DateTime? End, double Price,
    double Discount, double RequiredDeposit, double NetPaid, double Shortfall, double Refund, double PayAtVenue,
    string TripImpact, string Conflict, string PreviewToken)
{
    public IReadOnlyList<TransferSession> Sessions { get; init; } = Array.Empty<TransferSession>();
}
public record TransferSession(int Number, DateTime From, DateTime To);
internal record Destination(long Id, string Name, string Address, Point Location, long? OwnerId, bool Active);
internal record Source(IVenueCompletableReserve Row, long VenueId, string VenueName, DateTime? Start, DateTime? End,
    long PetId, double Price, double OriginalPaid, double Online, long? RebateId, double Discount,
    List<TransferPackage> Packages)
{
    public IReadOnlyList<TransferExtra> Extras { get; init; } = Array.Empty<TransferExtra>();
}
internal record TransferPlan(DateTime? Start, DateTime? End, double Price, double Online, int? Available,
    long? ServiceId, long? AssistanceId, List<TransferPackage> Packages, Func<TransferDiscount, Task> Apply,
    decimal GrossSitePercent = 0)
{
    public IReadOnlyList<TransferSession> Sessions { get; init; } = Array.Empty<TransferSession>();
    public IReadOnlyList<VenueServiceDiscounts.Line> ServiceLines { get; init; }
}
internal sealed record TransferDiscount(long? Id, double Amount, decimal? SiteFundedPercent)
{
    public static readonly TransferDiscount None = new(null, 0, null);
    public IReadOnlyList<(double Provider, double Site)> ItemShares { get; init; }

    public (double Provider, double Site) Split(double price, decimal percent)
    {
        var net = price - Amount;
        if (SiteFundedPercent.HasValue)
            return Application.Common.Helpers.VenueFundedRebateRules.Split(price, Amount, (double)((decimal)price * percent / 100m), SiteFundedPercent.Value);
        var site = (double)((decimal)net * percent / 100m);
        return (net - site, site);
    }
}

internal sealed class TransferException(string message) : Exception(message) { }
