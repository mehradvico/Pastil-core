using Application.Services.ClinicSrvs.ClinicReserveSrv.Iface;
using Application.Services.CoachSrvs.CoachReserveSrv.Iface;
using Application.Services.GroomerSrvs.GroomerReserveSrv.Iface;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv.Workflows
{
    public interface IUpcomingCapacityProbe
    {
        // null = failed/incomplete inspection; it must never be interpreted as no capacity.
        Task<bool?> HasAvailabilityAsync(string kind, long venueId, DateTime from, CancellationToken ct = default);
    }
    public class UpcomingCapacityProbe : IUpcomingCapacityProbe
    {
        private readonly IDataBaseContext _db;
        private readonly IClinicReserveService _clinic;
        private readonly ICoachReserveService _coach;
        private readonly IGroomerReserveService _groomer;
        public UpcomingCapacityProbe(IDataBaseContext db, IClinicReserveService clinic, ICoachReserveService coach, IGroomerReserveService groomer)
        { _db = db; _clinic = clinic; _coach = coach; _groomer = groomer; }

        public async Task<bool?> HasAvailabilityAsync(string kind, long venueId, DateTime from, CancellationToken ct = default)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var ids = kind switch
            {
                "clinic" => await _db.ClinicServicePackages.Where(p => p.ClinicService.ClinicId == venueId && p.Active && !p.Deleted && p.ClinicService.Active && p.ClinicService.Approved && !p.ClinicService.Deleted).Select(p => p.Id).ToListAsync(ct),
                "coach" => await _db.CoachServicePackages.Where(p => p.CoachService.CoachId == venueId && p.Active && !p.Deleted && p.CoachService.Active && p.CoachService.Approved && !p.CoachService.Deleted).Select(p => p.Id).ToListAsync(ct),
                "groomer" => await _db.GroomerServicePackages.Where(p => p.GroomerService.GroomerId == venueId && p.Active && !p.Deleted && p.GroomerService.Active && p.GroomerService.Approved && !p.GroomerService.Deleted).Select(p => p.Id).ToListAsync(ct),
                _ => null
            };
            if (ids == null) return null;
            var boardingIds = kind == "coach" ? await _db.CoachServicePackageTypes.Where(t => ids.Contains(t.CoachServicePackageId) && !t.Deleted && t.Mode == 38 && t.StayDays > 0).Select(t => t.CoachServicePackageId).Distinct().ToListAsync(ct) : new System.Collections.Generic.List<long>();
            foreach (var packageId in ids)
            {
                ct.ThrowIfCancellationRequested();
                if (watch.Elapsed > TimeSpan.FromSeconds(20)) return null;
                if (boardingIds.Contains(packageId))
                {
                    var stays = await _coach.GetBoardingAvailabilityAsync(venueId, packageId, from, 7);
                    if (!stays.IsSuccess || stays.Data == null) return null;
                    if (stays.Data.Days.Any(d => d.CanStart)) return true;
                    var hourlyMode = await _db.CoachServicePackageTypes.AnyAsync(t => t.CoachServicePackageId == packageId && !t.Deleted && (t.Mode != 38 || t.StayDays == null || t.StayDays <= 0), ct);
                    if (!hourlyMode) continue;
                }
                for (var i = 0; i < 7; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    if (watch.Elapsed > TimeSpan.FromSeconds(20)) return null;
                    var day = from.Date.AddDays(i);
                    if (kind == "clinic")
                    {
                        var result = await _clinic.GetAvailabilityAsync(venueId, day, packageId, null);
                        if (!result.IsSuccess || result.Data == null) return null;
                        if (result.Data.Slots.Any(s => s.Available > 0)) return true;
                    }
                    else if (kind == "coach")
                    {
                        var result = await _coach.GetAvailabilityAsync(venueId, day, packageId, null);
                        if (!result.IsSuccess || result.Data == null) return null;
                        if (result.Data.Slots.Any(s => s.Available > 0)) return true;
                    }
                    else
                    {
                        var result = await _groomer.GetAvailabilityAsync(venueId, day, packageId, null);
                        if (!result.IsSuccess || result.Data == null) return null;
                        if (result.Data.Slots.Any(s => s.Available > 0)) return true;
                    }
                }
            }
            return false;
        }
    }
}
