using Application.Common.Dto.LocationPoint;
using Application.Common.Dto.Result;
using Application.Common.Interface;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.TripSrv;

internal static class PetResanCoverage
{
    internal const int OutsideCity = 4601;
    internal const int BoundaryUnavailable = 4602;

    public static async Task<BaseResultDto<T>> GetErrorAsync<T>(
        IDataBaseContext context, PointDto origin, PointDto destination, PointDto secondDestination = null)
    {
        if (origin == null)
            return new BaseResultDto<T>(false, Resource.Notification.PleaseSetOrigin, data: default);
        if (destination == null)
            return new BaseResultDto<T>(false, Resource.Notification.PleaseSetDestination, data: default);

        return await GetSelectionErrorAsync<T>(context, origin, destination, secondDestination);
    }

    // Only the map check accepts an incomplete route. Pricing and booking still require both stops.
    public static async Task<BaseResultDto<T>> GetSelectionErrorAsync<T>(
        IDataBaseContext context, PointDto origin, PointDto destination, PointDto secondDestination)
    {
        if ((origin == null && destination == null && secondDestination == null)
            || (origin != null && !IsValid(origin)) || (destination != null && !IsValid(destination))
            || (secondDestination != null && !IsValid(secondDestination)))
            return new BaseResultDto<T>(false, Resource.Notification.InvalidData, data: default);

        var from = ToPoint(origin);
        var to = ToPoint(destination);
        var second = ToPoint(secondDestination);

        // The province identifies the city. Only the city's own boundary defines coverage.
        var coverage = await context.Cities.AsNoTracking()
            .Where(c => c.Name == "تهران"
                && (c.State.EnName == "Tehran" || c.State.Name == "تهران" || c.State.Name == "استان تهران")
                && c.Boundary != null && !c.Boundary.IsEmpty && c.Boundary.SRID == 4326)
            .Select(c => new
            {
                Origin = from == null || c.Boundary.Intersects(from),
                Destination = to == null || c.Boundary.Intersects(to),
                SecondDestination = second == null || c.Boundary.Intersects(second)
            })
            .FirstOrDefaultAsync();

        if (coverage == null)
            return new BaseResultDto<T>(false, Resource.Notification.PetResanCoverageUnavailable, data: default, code: BoundaryUnavailable);

        var field = !coverage.Origin ? "origin" : !coverage.Destination ? "destination"
            : !coverage.SecondDestination ? "secondDestination" : null;
        return field == null ? null
            : new BaseResultDto<T>(false, Resource.Notification.PetResanOutsideCity, field, default, OutsideCity);
    }

    private static bool IsValid(PointDto point) =>
        point.x is >= -180 and <= 180 && point.y is >= -90 and <= 90 && (point.x != 0 || point.y != 0);

    private static Point ToPoint(PointDto point) =>
        point == null ? null : new Point(point.x, point.y) { SRID = 4326 };
}
