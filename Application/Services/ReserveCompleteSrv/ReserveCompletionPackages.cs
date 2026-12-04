using Application.Common.Dto.Result;
using Application.Services.ClinicSrvs.ClinicReserveItemSrv.Dto;
using Application.Services.ClinicSrvs.ClinicReserveItemSrv.Iface;
using Application.Services.ReservePackageSrv;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ReserveCompleteSrv
{
    public class ReserveCompletionPackageChanges
    {
        public long[] AddPackageIds { get; set; } = Array.Empty<long>();
        public long[] RemovePackageIds { get; set; } = Array.Empty<long>();
        public string RemovalReason { get; set; }
        public bool HasChanges => (AddPackageIds?.Length ?? 0) + (RemovePackageIds?.Length ?? 0) > 0;
    }

    /// <summary>Called only by a validated completion flow inside its transaction.</summary>
    public class ReserveCompletionPackages
    {
        private readonly IDataBaseContext _context;
        private readonly IClinicReserveItemService _clinic;
        private readonly VenueReservePackageService _venue;

        public ReserveCompletionPackages(IDataBaseContext context, IClinicReserveItemService clinic,
            VenueReservePackageService venue)
        {
            _context = context; _clinic = clinic; _venue = venue;
        }

        public async Task<string> ApplyAsync(string kind, long reserveId, ReserveCompletionPackageChanges changes,
            long actor, bool admin)
        {
            if (changes == null || !changes.HasChanges) return null;
            if (_context.CurrentTransaction == null) throw new InvalidOperationException("Completion requires a transaction.");
            var add = changes.AddPackageIds ?? Array.Empty<long>();
            var remove = changes.RemovePackageIds ?? Array.Empty<long>();
            if (add.Length > 100 || remove.Length > 100 || add.Concat(remove).Any(id => id <= 0)
                || add.Distinct().Count() != add.Length || remove.Distinct().Count() != remove.Length
                || add.Intersect(remove).Any()) return Resource.Notification.InvalidData;
            if (remove.Length > 0 && (string.IsNullOrWhiteSpace(changes.RemovalReason) || changes.RemovalReason.Trim().Length > 1000))
                return Resource.Notification.PleaseEnterCancelDetail;

            long[] active;
            if (kind == "clinic")
                active = await _context.ClinicReserveItems.Where(i => i.ClinicReserveId == reserveId && i.Status != 3)
                    .Select(i => i.ClinicServicePackageId).ToArrayAsync();
            else if (kind == "coach")
                active = await _context.CoachReserveItems.Where(i => i.CoachReserveId == reserveId)
                    .Select(i => i.CoachServicePackageId).ToArrayAsync();
            else if (kind == "groomer")
                active = await _context.GroomerReserveItems.Where(i => i.GroomerReserveId == reserveId)
                    .Select(i => i.GroomerServicePackageId).ToArrayAsync();
            else return Resource.Notification.InvalidData;

            var remaining = active.Except(remove).Concat(add).ToArray();
            if (!admin && remaining.Length == 0 && remove.Length > 0 && !remove.Except(active).Any())
                return Application.Services.ReservationCancellationSrv.ReservationCancellationCases.LastPackageMessage;
            if (remove.Except(active).Any() || add.Intersect(active).Any() || remaining.Length == 0
                || ((kind == "coach" || kind == "groomer") && remaining.Length > 5))
                return Resource.Notification.InvalidData;

            // Add first so replacing every old package does not accidentally cancel the reservation.
            foreach (var id in add)
            {
                BaseResultDto result = kind switch
                {
                    "clinic" => await _clinic.AddAsync(reserveId, new ClinicReserveItemAddDto { PackageId = id }, actor, admin, true),
                    _ => await _venue.AddAsync(kind, reserveId, new VenueReservePackageChangeDto { PackageId = id }, actor, admin, true)
                };
                if (!result.IsSuccess) return result.Messages.FirstOrDefault()?.Item1 ?? Resource.Notification.Unsuccess;
            }
            foreach (var id in remove)
            {
                BaseResultDto result = kind switch
                {
                    "clinic" => await _clinic.SetStatusAsync(reserveId, id, new ClinicReserveItemStatusDto { Status = 3, Reason = changes.RemovalReason }, actor, admin, true),
                    _ => await _venue.RemoveAsync(kind, reserveId, id, changes.RemovalReason, actor, admin, true)
                };
                if (!result.IsSuccess) return result.Messages.FirstOrDefault()?.Item1 ?? Resource.Notification.Unsuccess;
            }
            return null;
        }
    }
}
