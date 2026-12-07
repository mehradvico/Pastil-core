using Application.Common.Enumerable;
using Application.Common.Helpers;
using Application.Services.ClinicSrvs.ClinicReserveItemSrv;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Entities.Entities.CoachField;
using Entities.Entities.CommonField;
using Entities.Entities.GroomerField;
using Entities.Entities.PastilClubField;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Order.RebateSrv
{
    internal sealed class VenueServiceDiscounts(IDataBaseContext context)
    {
        internal sealed record Line(long ServiceId, long AssistanceId, long PackageId, double OnlineAmount, decimal CommissionPercent)
        {
            internal (double Provider, double Site) GrossShares
            {
                get
                {
                    var site = (double)Math.Round((decimal)OnlineAmount * Math.Clamp(CommissionPercent, 0m, 100m) / 100m,
                        0, MidpointRounding.AwayFromZero);
                    site = Math.Min(OnlineAmount, site);
                    return (OnlineAmount - site, site);
                }
            }
        }

        private sealed record Service(long Id, long AssistanceId, decimal CommissionPercent, decimal VenuePercent);

        internal static bool IsVenue(ClubRewardTargetTypeEnum? venue) =>
            venue is ClubRewardTargetTypeEnum.Clinic or ClubRewardTargetTypeEnum.Coach or ClubRewardTargetTypeEnum.Groomer;

        internal static bool IsScoped(Rebate rebate) =>
            IsScoped(rebate?.ScopeType);

        internal static bool IsScoped(VenueRebateScopeEnum? scope) =>
            SupportsAutomaticScope(scope) || scope == VenueRebateScopeEnum.Specialty;

        internal static bool SupportsAutomaticScope(VenueRebateScopeEnum? scope) =>
            scope is VenueRebateScopeEnum.Service or VenueRebateScopeEnum.Package;

        private static bool Matches(Rebate rebate, Line line) =>
            line.ServiceId > 0 && line.OnlineAmount > 0 &&
            RebateService.MatchesScope(rebate, line.ServiceId, line.AssistanceId, packageId: line.PackageId);

        internal static double EligibleAmount(Rebate rebate, IReadOnlyList<Line> lines) =>
            lines.Where(line => Matches(rebate, line)).Sum(line => line.OnlineAmount);

        internal static bool CanFund(Rebate rebate, IReadOnlyList<Line> lines, double discount)
        {
            var eligible = lines.Where(line => Matches(rebate, line)).ToList();
            return eligible.Count > 0 && VenueFundedRebateRules.CanFund(eligible.Sum(line => line.OnlineAmount),
                discount, eligible.Sum(line => line.GrossShares.Site), VenueFundedRebateRules.SitePercent(rebate));
        }

        internal static (double Provider, double Site)[] Allocate(Rebate rebate, IReadOnlyList<Line> lines, double discount)
        {
            var shares = lines.Select(line => line.GrossShares).ToArray();
            var eligible = Enumerable.Range(0, lines.Count).Where(index => Matches(rebate, lines[index])).ToArray();
            if (discount <= 0)
                return shares;
            if (eligible.Length == 0)
                throw new InvalidOperationException("No reservation item matches the applied discount.");
            var net = VenueFundedRebateRules.Allocate(eligible.Select(index => shares[index]).ToList(),
                discount, VenueFundedRebateRules.SitePercent(rebate));
            for (var index = 0; index < eligible.Length; index++)
                shares[eligible[index]] = net[index];
            return shares;
        }

        internal static double Amount(Rebate rebate, double basePrice) =>
            Math.Clamp(RebateService.ApplyClubMaximum(rebate, rebate.IsPriceRebate
                ? rebate.PriceValue : Math.Round(basePrice * rebate.PriceValue / 100)), 0, basePrice);

        internal async Task<(long? Id, double Amount)> FindAutomaticAsync(ClubRewardTargetTypeEnum venue, long venueId,
            IEnumerable<(long ServiceId, long PackageId, double OnlineAmount)> items)
        {
            var parts = items.Where(item => item.OnlineAmount > 0).ToList();
            if (parts.Count == 0)
                return (null, 0);
            var services = parts.Select(item => item.ServiceId).Distinct().ToArray();
            var packages = parts.Select(item => item.PackageId).Distinct().ToArray();
            var today = DateTime.Today;
            var candidates = await context.Rebate.AsNoTracking()
                .Where(rebate => rebate.IsAutomatic && rebate.Active && !rebate.Deleted &&
                    rebate.TargetType == venue && rebate.TargetId == venueId &&
                    rebate.ScopeId.HasValue &&
                    ((rebate.ScopeType == VenueRebateScopeEnum.Service && services.Contains(rebate.ScopeId.Value)) ||
                     (rebate.ScopeType == VenueRebateScopeEnum.Package && packages.Contains(rebate.ScopeId.Value))) &&
                    rebate.StartDatetime <= today && rebate.EndDatetime >= today)
                .OrderBy(rebate => rebate.Id).ToListAsync();
            if (candidates.Count == 0)
                return (null, 0);
            var lines = Load(venue, parts);
            return candidates.Select(rebate => (Id: (long?)rebate.Id, Amount: ScopedAmount(rebate, lines)))
                .Where(quote => quote.Amount > 0).OrderByDescending(quote => quote.Amount).FirstOrDefault();
        }

        internal static double ScopedAmount(Rebate rebate, IReadOnlyList<Line> lines)
        {
            var basePrice = EligibleAmount(rebate, lines);
            var amount = Amount(rebate, basePrice);
            return basePrice >= rebate.MinCartPrice && CanFund(rebate, lines, amount) ? amount : 0;
        }

        internal static (long? Id, double Amount) Requote(Rebate rebate, IReadOnlyList<Line> lines)
        {
            if (!rebate.Active || rebate.Deleted || rebate.StartDatetime.Date > DateTime.Today ||
                rebate.EndDatetime.Date < DateTime.Today)
                return (null, 0);
            var amount = ScopedAmount(rebate, lines);
            return amount > 0 ? (rebate.Id, amount) : (null, 0);
        }

        internal async Task<bool> SnapshotAsync(PaymentCallbackTypeEnum type, long reserveId, Rebate rebate)
        {
            switch (type)
            {
                case PaymentCallbackTypeEnum.ClinicReserve:
                {
                    var reserve = await context.ClinicReserves.AsTracking().Include(row => row.Items)
                        .SingleAsync(row => row.Id == reserveId);
                    if (!VenueFundedRebateRules.IsFundedBy(rebate, ClubRewardTargetTypeEnum.Clinic, reserve.ClinicId))
                        return false;
                    var items = reserve.Items.Where(item => item.Status != (int)ClinicReserveItemStatusEnum.Cancelled)
                        .OrderBy(item => item.Id).ToList();
                    reserve.ServiceRebateQuoted = Snapshot(reserve, rebate, Lines(reserve, items), reserve.RebatePrice,
                        reserve.PaymentPrice, items.Count, (index, percent, share) =>
                        {
                            items[index].CommissionPercent = percent;
                            items[index].ProviderShare = share.Provider;
                            items[index].SiteShare = share.Site;
                        });
                    return reserve.ServiceRebateQuoted;
                }
                case PaymentCallbackTypeEnum.CoachReserve:
                {
                    var reserve = await context.CoachReserves.AsTracking().Include(row => row.Items)
                        .SingleAsync(row => row.Id == reserveId);
                    if (!VenueFundedRebateRules.IsFundedBy(rebate, ClubRewardTargetTypeEnum.Coach, reserve.CoachId))
                        return false;
                    var items = reserve.Items.OrderBy(item => item.Id).ToList();
                    reserve.ServiceRebateQuoted = Snapshot(reserve, rebate, Lines(reserve, items), reserve.RebatePrice,
                        reserve.PaymentPrice, items.Count, (index, percent, share) =>
                        {
                            items[index].CommissionPercent = percent;
                            items[index].ProviderShare = share.Provider;
                            items[index].SiteShare = share.Site;
                        });
                    return reserve.ServiceRebateQuoted;
                }
                case PaymentCallbackTypeEnum.GroomerReserve:
                {
                    var reserve = await context.GroomerReserves.AsTracking().Include(row => row.Items)
                        .SingleAsync(row => row.Id == reserveId);
                    if (!VenueFundedRebateRules.IsFundedBy(rebate, ClubRewardTargetTypeEnum.Groomer, reserve.GroomerId))
                        return false;
                    var items = reserve.Items.OrderBy(item => item.Id).ToList();
                    reserve.ServiceRebateQuoted = Snapshot(reserve, rebate, Lines(reserve, items), reserve.RebatePrice,
                        reserve.PaymentPrice, items.Count, (index, percent, share) =>
                        {
                            items[index].CommissionPercent = percent;
                            items[index].ProviderShare = share.Provider;
                            items[index].SiteShare = share.Site;
                        });
                    return reserve.ServiceRebateQuoted;
                }
                default:
                    return false;
            }
        }

        private static bool Snapshot(IVenueCompletableReserve reserve, Rebate rebate, IReadOnlyList<Line> lines,
            double discount, double paymentPrice, int itemCount, Action<int, decimal, (double Provider, double Site)> setItem)
        {
            if (discount <= 0 || Math.Abs(ScopedAmount(rebate, lines) - discount) > 0.01 ||
                Math.Abs(lines.Sum(line => line.OnlineAmount) - discount - paymentPrice) > 0.01)
                return false;
            var net = Allocate(rebate, lines, discount);
            for (var index = 0; index < itemCount; index++)
                setItem(index, lines[index].CommissionPercent, net[index]);
            reserve.ProviderShare = net.Sum(share => share.Provider);
            reserve.SiteShare = net.Sum(share => share.Site);
            reserve.CommissionPercent = paymentPrice > 0
                ? Math.Round((decimal)reserve.SiteShare * 100m / (decimal)paymentPrice, 2)
                : lines[0].CommissionPercent;
            return true;
        }

        internal IReadOnlyList<Line> Lines(ClinicReserve reserve, IEnumerable<ClinicReserveItem> items = null)
        {
            items ??= context.ClinicReserveItems.AsNoTracking().Where(item =>
                item.ClinicReserveId == reserve.Id && item.Status != (int)ClinicReserveItemStatusEnum.Cancelled)
                .OrderBy(item => item.Id).ToList();
            return Load(ClubRewardTargetTypeEnum.Clinic,
                Parts(items.Select(item => (item.ClinicServiceId, item.ClinicServicePackageId, item.OnlineAmount)),
                    reserve.ClinicServiceId, reserve.ClinicServicePackageId, reserve.OnlineAmount));
        }

        internal IReadOnlyList<Line> Lines(CoachReserve reserve, IEnumerable<CoachReserveItem> items = null)
        {
            items ??= context.CoachReserveItems.AsNoTracking().Where(item =>
                item.CoachReserveId == reserve.Id).OrderBy(item => item.Id).ToList();
            return Load(ClubRewardTargetTypeEnum.Coach,
                Parts(items.Select(item => (item.CoachServiceId, item.CoachServicePackageId, item.OnlineAmount)),
                    reserve.CoachServiceId, reserve.CoachServicePackageId, reserve.OnlineAmount));
        }

        internal IReadOnlyList<Line> Lines(GroomerReserve reserve, IEnumerable<GroomerReserveItem> items = null)
        {
            items ??= context.GroomerReserveItems.AsNoTracking().Where(item =>
                item.GroomerReserveId == reserve.Id).OrderBy(item => item.Id).ToList();
            var lines = Load(ClubRewardTargetTypeEnum.Groomer,
                Parts(items.Select(item => (item.GroomerServiceId, item.GroomerServicePackageId, item.OnlineAmount)),
                    reserve.GroomerServiceId, reserve.GroomerServicePackageId, Math.Max(0, reserve.OnlineAmount - reserve.PickupFee)));
            if (reserve.PickupFee > 0)
            {
                var percent = reserve.Groomer?.CommissionPercent ?? context.Groomers.AsNoTracking()
                    .Where(venue => venue.Id == reserve.GroomerId).Select(venue => venue.CommissionPercent).First();
                lines.Add(new(0, 0, 0, reserve.PickupFee, percent));
            }
            return lines;
        }

        private static List<(long ServiceId, long PackageId, double OnlineAmount)> Parts(
            IEnumerable<(long ServiceId, long PackageId, double OnlineAmount)> items, long primaryService, long primaryPackage, double online)
        {
            var parts = items.ToList();
            var residual = online - parts.Sum(item => item.OnlineAmount);
            if (parts.Count == 0 || residual > 0.000001)
            {
                // Older bookings may still store their primary package only on the reservation.
                var package = parts.Any(item => item.PackageId == primaryPackage) ? 0 : primaryPackage;
                parts.Add((primaryService, package, Math.Max(0, residual)));
            }
            return parts;
        }

        private List<Line> Load(ClubRewardTargetTypeEnum venue, List<(long ServiceId, long PackageId, double OnlineAmount)> parts)
        {
            var ids = parts.Select(item => item.ServiceId).Distinct().ToArray();
            IQueryable<Service> query = venue switch
            {
                ClubRewardTargetTypeEnum.Clinic => context.ClinicServices.AsNoTracking().Where(service => ids.Contains(service.Id))
                    .Select(service => new Service(service.Id, service.AssistanceId, service.CommissionPercent, service.Clinic.CommissionPercent)),
                ClubRewardTargetTypeEnum.Coach => context.CoachServices.AsNoTracking().Where(service => ids.Contains(service.Id))
                    .Select(service => new Service(service.Id, service.AssistanceId, service.CommissionPercent, service.Coach.CommissionPercent)),
                ClubRewardTargetTypeEnum.Groomer => context.GroomerServices.AsNoTracking().Where(service => ids.Contains(service.Id))
                    .Select(service => new Service(service.Id, service.AssistanceId, service.CommissionPercent, service.Groomer.CommissionPercent)),
                _ => throw new ArgumentOutOfRangeException(nameof(venue))
            };
            var services = query.ToDictionary(service => service.Id);
            return parts.Select(item =>
            {
                var service = services[item.ServiceId];
                var percent = service.CommissionPercent > 0 ? service.CommissionPercent : service.VenuePercent;
                return new Line(item.ServiceId, service.AssistanceId, item.PackageId, item.OnlineAmount, percent);
            }).ToList();
        }
    }
}
