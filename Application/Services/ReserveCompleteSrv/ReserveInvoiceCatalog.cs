using Application.Common.Helpers;
using Application.Services.CoachSrvs.CoachReserveSrv;
using Microsoft.EntityFrameworkCore;
using Entities.Entities.CommonField;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReserveCompleteSrv
{
    public sealed record ReserveInvoiceCatalogItem(long Id, string Name, string Service, decimal? CatalogUnitPrice);

    public static class ReserveInvoiceCatalog
    {
        public const int AnalysisLimit = 500;

        public static async Task<List<ReserveInvoiceCatalogItem>> LoadAsync(IDataBaseContext context, string kind, long reserveId,
            CancellationToken ct, long[] onlyIds = null)
        {
            if (onlyIds?.Length == 0) return new();
            if (kind == "pansion" || kind == "school")
            {
                var scope = await new StaySchoolReserveCompletion(context).ScopeAsync(kind, reserveId);
                if (!scope.Exists) return new();
                return await FinishAsync(context.ReserveExtraPackages.AsNoTracking()
                    .Where(p => p.Kind == kind && p.VenueId == scope.VenueId && p.Active),
                    p => new ReserveInvoiceCatalogItem(p.Id, p.Name, "خدمات اضافه", Toman(p.Price)),
                    p => context.ReserveExtraPackageItems.Any(i => i.Kind == kind && i.ReserveId == reserveId && !i.Removed && i.PackageId == p.Id), onlyIds, ct);
            }
            if (kind == "clinic")
            {
                var r = await context.ClinicReserves.Where(x => x.Id == reserveId)
                    .Select(x => new { x.ClinicId, x.Mode, x.UserPet.Size }).FirstOrDefaultAsync(ct);
                if (r == null) return new();
                var packages = context.ClinicServicePackages.AsNoTracking().Where(p => p.ClinicService.ClinicId == r.ClinicId
                    && p.Active && !p.Deleted && p.ClinicService.Active && p.ClinicService.Approved && !p.ClinicService.Deleted);
                if (onlyIds == null)
                {
                    packages = packages.Where(p => !p.Types.Any(t => !t.Deleted) || p.Types.Any(t => !t.Deleted && t.Mode == r.Mode));
                    packages = await VenuePetSizes.WhereMatchesAsync(packages, new[] { r.Size }, ct);
                }
                return await FinishAsync(packages, p => new ReserveInvoiceCatalogItem(p.Id, p.Name, p.ClinicService.Assistance.Name,
                    Toman(p.Types.Where(t => !t.Deleted && t.Mode == r.Mode).Select(t => (double?)t.Price).FirstOrDefault() ?? p.Price)),
                    p => context.ClinicReserveItems.Any(i => i.ClinicReserveId == reserveId && i.Status != 3 && i.ClinicServicePackageId == p.Id), onlyIds, ct);
            }
            if (kind == "coach")
            {
                var r = await context.CoachReserves.Where(x => x.Id == reserveId)
                    .Select(x => new { x.CoachId, x.Mode, x.StayDays, x.UserPet.Size }).FirstOrDefaultAsync(ct);
                if (r == null) return new();
                var boarding = CoachReserveRules.IsBoardingMode(r.Mode);
                var packages = context.CoachServicePackages.AsNoTracking().Where(p => p.CoachService.CoachId == r.CoachId
                    && p.Active && !p.Deleted && p.CoachService.Active && p.CoachService.Approved && !p.CoachService.Deleted);
                if (onlyIds == null)
                {
                    packages = packages.Where(p => (!p.Types.Any(t => !t.Deleted) && (!boarding || r.StayDays == null))
                        || p.Types.Any(t => !t.Deleted && t.Mode == r.Mode && (!boarding || t.StayDays == r.StayDays)));
                    packages = await VenuePetSizes.WhereMatchesAsync(packages, new[] { r.Size }, ct);
                }
                return await FinishAsync(packages, p => new ReserveInvoiceCatalogItem(p.Id, p.Name, p.CoachService.Assistance.Name,
                    Toman((p.Types.Where(t => !t.Deleted && t.Mode == r.Mode).Select(t => (double?)t.Price).FirstOrDefault() ?? p.Price)
                        + (boarding ? CoachReserveRules.BoardingFee(p.Types.Where(t => !t.Deleted && t.Mode == r.Mode)
                            .Select(t => t.DailyPrice).FirstOrDefault(), r.StayDays) : 0))),
                    p => context.CoachReserveItems.Any(i => i.CoachReserveId == reserveId && i.CoachServicePackageId == p.Id), onlyIds, ct);
            }
            if (kind == "groomer")
            {
                var r = await context.GroomerReserves.Where(x => x.Id == reserveId)
                    .Select(x => new { x.GroomerId, x.IsHomeService, x.UserPet.Size }).FirstOrDefaultAsync(ct);
                if (r == null) return new();
                var packages = context.GroomerServicePackages.AsNoTracking().Where(p => p.GroomerService.GroomerId == r.GroomerId
                    && p.Active && !p.Deleted && p.GroomerService.Active && p.GroomerService.Approved && !p.GroomerService.Deleted);
                if (onlyIds == null)
                {
                    packages = packages.Where(p => r.IsHomeService ? p.GroomerService.Groomer.ServiceAtHome : p.GroomerService.Groomer.ServiceInSalon);
                    packages = await VenuePetSizes.WhereMatchesAsync(packages, new[] { r.Size }, ct);
                }
                return await FinishAsync(packages, p => new ReserveInvoiceCatalogItem(p.Id, p.Name, p.GroomerService.Assistance.Name, Toman(p.Price)),
                    p => context.GroomerReserveItems.Any(i => i.GroomerReserveId == reserveId && i.GroomerServicePackageId == p.Id), onlyIds, ct);
            }
            return new();
        }

        private static decimal? Toman(double price) => double.IsFinite(price) && price is >= 0 and <= 1e15
            ? decimal.Round((decimal)price, 2, MidpointRounding.AwayFromZero) : null;

        private static Task<List<ReserveInvoiceCatalogItem>> FinishAsync<T>(IQueryable<T> query,
            Expression<Func<T, ReserveInvoiceCatalogItem>> selector, Expression<Func<T, bool>> onReserve,
            long[] onlyIds, CancellationToken ct) where T : Id_Field
        {
            if (onlyIds != null) return query.Where(p => onlyIds.Contains(p.Id)).Select(selector).ToListAsync(ct);
            // Fetch one extra row to signal truncation. Keep the reservation's existing packages in view.
            return query.OrderByDescending(onReserve).ThenBy(p => p.Id).Take(AnalysisLimit + 1).Select(selector).ToListAsync(ct);
        }
    }
}
