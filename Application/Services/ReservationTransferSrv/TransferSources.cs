using Application.Common.Enumerable.Code;
using Application.Services.SchoolSrvs.SchoolCourseSrv;
using Entities.Entities.CommonField;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationTransferSrv;

public sealed partial class ReservationTransferService
{
    private async Task<Source> SourceAsync(string kind, long id, CancellationToken ct)
    {
        const string unavailable = "این رزرو برای انتقال در دسترس نیست.";
        if (kind is "clinic" or "coach" && _calls?.HasParticipants(kind, id) == true)
            throw new TransferException("انتقال پس از خروج شرکت‌کنندگان از تماس جاری امکان‌پذیر است.");
        Source source;
        switch (kind)
        {
            case "clinic":
            {
                var r = await _db.ClinicReserves.AsTracking().Include(x => x.Clinic).Include(x => x.UserPet)
                    .Include(x => x.ClinicServicePackage).Include(x => x.ClinicService)
                    .Include(x => x.Items).ThenInclude(i => i.ClinicService)
                    .Include(x => x.Items).ThenInclude(i => i.ClinicServicePackage)
                    .SingleOrDefaultAsync(x => x.Id == id, ct);
                if (r == null || !r.IsReserved || r.Status != 1 || r.CallStartDate.HasValue) throw new TransferException(unavailable);
                var packages = r.Items.Where(i => i.Status != 3).OrderByDescending(i => i.ClinicServicePackageId == r.ClinicServicePackageId).ThenBy(i => i.Id)
                    .Select(i => new TransferPackage(i.ClinicServicePackageId, i.PackageName ?? i.ClinicServicePackage.Name,
                        i.ClinicService.AssistanceId, i.PackagePrice)).ToList();
                if (!r.Items.Any(i => i.ClinicServicePackageId == r.ClinicServicePackageId))
                    packages.Insert(0, new(r.ClinicServicePackageId, r.ClinicServicePackage.Name, r.ClinicService.AssistanceId,
                        Math.Max(0, r.PackagePrice - packages.Sum(p => p.Price))));
                if (packages.Count == 0) throw new TransferException(unavailable);
                source = new(r, r.ClinicId, r.Clinic.Name, r.DoDate, r.EndDate, r.UserPetId, r.Price, r.PaymentPrice,
                    r.OnlineAmount, r.RebateId, r.RebatePrice, packages);
                break;
            }
            case "groomer":
            {
                var r = await _db.GroomerReserves.AsTracking().Include(x => x.Groomer).Include(x => x.UserPet)
                    .Include(x => x.GroomerServicePackage).Include(x => x.GroomerService)
                    .Include(x => x.Items).ThenInclude(i => i.GroomerService)
                    .Include(x => x.Items).ThenInclude(i => i.GroomerServicePackage)
                    .SingleOrDefaultAsync(x => x.Id == id, ct);
                if (r == null || !r.IsReserved || r.Status != 1) throw new TransferException(unavailable);
                var packages = r.Items.OrderByDescending(i => i.GroomerServicePackageId == r.GroomerServicePackageId).ThenBy(i => i.Id)
                    .Select(i => new TransferPackage(i.GroomerServicePackageId, i.GroomerServicePackage.Name,
                        i.GroomerService.AssistanceId, i.PackagePrice)).ToList();
                if (!r.Items.Any(i => i.GroomerServicePackageId == r.GroomerServicePackageId))
                    packages.Insert(0, new(r.GroomerServicePackageId, r.GroomerServicePackage.Name, r.GroomerService.AssistanceId,
                        Math.Max(0, r.PackagePrice - packages.Sum(p => p.Price))));
                if (packages.Count == 0) throw new TransferException(unavailable);
                source = new(r, r.GroomerId, r.Groomer.Name, r.DoDate, r.EndDate, r.UserPetId, r.Price, r.PaymentPrice,
                    r.OnlineAmount, r.RebateId, r.RebatePrice, packages);
                break;
            }
            case "coach":
            {
                var r = await _db.CoachReserves.AsTracking().Include(x => x.Coach).Include(x => x.UserPet)
                    .Include(x => x.CoachServicePackage).Include(x => x.CoachService)
                    .Include(x => x.Items).ThenInclude(i => i.CoachService)
                    .Include(x => x.Items).ThenInclude(i => i.CoachServicePackage)
                    .SingleOrDefaultAsync(x => x.Id == id, ct);
                if (r == null || !r.IsReserved || r.Status != 1 || r.CallStartDate.HasValue) throw new TransferException(unavailable);
                var sessions = _db.CoachTrainingSessions.Where(x => x.CoachReserveId == id && !x.Cancelled);
                if (await sessions.AnyAsync(x => x.CompletedAtUtc.HasValue, ct)) throw new TransferException(unavailable);
                var packages = r.Items.OrderByDescending(i => i.CoachServicePackageId == r.CoachServicePackageId).ThenBy(i => i.Id)
                    .Select(i => new TransferPackage(i.CoachServicePackageId, i.PackageName ?? i.CoachServicePackage.Name,
                        i.CoachService.AssistanceId, i.PackagePrice)).ToList();
                if (!r.Items.Any(i => i.CoachServicePackageId == r.CoachServicePackageId))
                    packages.Insert(0, new(r.CoachServicePackageId, r.CoachServicePackage.Name, r.CoachService.AssistanceId,
                        Math.Max(0, r.PackagePrice - packages.Sum(p => p.Price))));
                if (packages.Count == 0) throw new TransferException(unavailable);
                source = new(r, r.CoachId, r.Coach.Name, r.DoDate, r.EndDate, r.UserPetId, r.Price, r.PaymentPrice,
                    r.OnlineAmount, r.RebateId, r.RebatePrice, packages);
                break;
            }
            case "pansion":
            {
                var r = await _db.PansionReserves.AsTracking().Include(x => x.Pansion).Include(x => x.UserPet)
                    .SingleOrDefaultAsync(x => x.Id == id, ct);
                if (r == null || !r.IsReserved || r.StatusId != (long)PansionReserveStatusEnum.PansionReserveState_Paid ||
                    await _db.PansionStayEvents.AnyAsync(x => x.PansionReserveId == id, ct)) throw new TransferException(unavailable);
                var start = r.FromDate;
                var end = r.ToDate;
                if (r.SchoolCreateDate.HasValue && TimeSpan.TryParse(r.StartTime, out var from) && TimeSpan.TryParse(r.EndTime, out var to))
                {
                    start = r.SchoolCreateDate.Value.Date + from;
                    end = r.SchoolCreateDate.Value.Date + to;
                }
                source = new(r, r.PansionId, r.Pansion.Name, start, end, r.UserPetId, r.Price, r.PaymentPrice,
                    r.Price, r.RebateId, r.RebatePrice, new());
                break;
            }
            case "school":
            {
                var r = await _db.SchoolReserves.AsTracking().Include(x => x.UserPet).Include(x => x.SchoolCourse).ThenInclude(c => c.School)
                    .SingleOrDefaultAsync(x => x.Id == id, ct);
                if (r == null || !r.IsReserved || r.StatusId != (int)SchoolReserveStatusEnum.Paid ||
                    await _db.SchoolAttendances.AnyAsync(x => x.SchoolReserveId == id && x.Present, ct) ||
                    await _db.SchoolProgresses.AnyAsync(x => x.SchoolReserveId == id, ct)) throw new TransferException(unavailable);
                var sessions = await SchoolCourseRules.SessionStartsAsync(_db, r.SchoolCourseId);
                var start = r.ScheduledAt ?? sessions.Select(x => (DateTime?)x).Min();
                var end = sessions.Select(x => (DateTime?)x).Max()?.AddMinutes(r.SchoolCourse.SessionDurationMinutes);
                source = new(r, r.SchoolCourse.SchoolId, r.SchoolCourse.School.Name, start, end, r.UserPetId, r.Price,
                    r.PaymentPrice, r.Price, r.RebateId, r.RebatePrice,
                    new() { new(r.SchoolCourseId, r.SchoolCourse.Name, 0, r.Price) });
                break;
            }
            default: throw new TransferException(Resource.Notification.InvalidData);
        }
        if (source.Row.IsCancel || source.Row.Permitted || source.Row.DoneDate.HasValue || source.Row.FinalCommissionApplied ||
            await _db.ReservationAutomationFacts.AnyAsync(f => f.Kind == kind && f.ReserveId == id &&
                (f.StartedAt.HasValue || f.CustomerCompletedAt.HasValue || f.HandoverAt.HasValue), ct))
            throw new TransferException(unavailable);
        if (source.Start <= DateTime.Now && !await _db.ReservationCancellationRequests.AnyAsync(x =>
            x.Kind == kind && x.ReserveId == id && x.Status == "pending", ct))
            throw new TransferException("زمان رزرو گذشته است و درخواست لغو بازی برای بررسی وجود ندارد.");
        if (kind is "pansion" or "school")
        {
            var extras = await _db.ReserveExtraPackageItems.AsNoTracking().Where(e => e.Kind == kind && e.ReserveId == id && !e.Removed)
                .OrderBy(e => e.Id).Select(e => new TransferExtra(e.PackageId, e.Name, e.Price)).ToListAsync(ct);
            source = source with { Extras = extras };
        }
        return source;
    }

    private IQueryable<Destination> VenueQuery(string kind, long? venueId = null) => kind switch
    {
        "clinic" => _db.Clinics.AsNoTracking().Where(v => !venueId.HasValue || v.Id == venueId).Select(v => new Destination(v.Id, v.Name, v.AddressValue,
            v.Location, v.OwnerId, v.Active && v.Approved && !v.Deleted)),
        "groomer" => _db.Groomers.AsNoTracking().Where(v => !venueId.HasValue || v.Id == venueId).Select(v => new Destination(v.Id, v.Name, v.AddressValue,
            v.Location, v.OwnerId, v.Active && v.Approved && !v.Deleted)),
        "coach" => _db.Coaches.AsNoTracking().Where(v => !venueId.HasValue || v.Id == venueId).Select(v => new Destination(v.Id, v.Name, v.AddressValue,
            v.Location, v.OwnerId, v.Active && v.Approved && !v.Deleted)),
        "pansion" => _db.Pansions.AsNoTracking().Where(v => !venueId.HasValue || v.Id == venueId).Select(v => new Destination(v.Id, v.Name, v.AddressValue,
            v.Location, v.Provider == null ? (long?)null : v.Provider.UserId, v.Active && v.Approve && !v.Deleted)),
        "school" => _db.Schools.AsNoTracking().Where(v => !venueId.HasValue || v.Id == venueId).Select(v => new Destination(v.Id, v.Name, v.AddressValue,
            v.Location, v.Provider == null ? (long?)null : v.Provider.UserId, v.Active && v.Approve && !v.Deleted)),
        _ => throw new TransferException(Resource.Notification.InvalidData)
    };
}
