using Application.Common.Enumerable.Code;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReserveCompleteSrv
{
    public static class ReserveInvoiceAccess
    {
        public static async Task<(bool Exists, bool CanRead, bool CanEdit)> CheckAsync(
            IDataBaseContext context, string kind, long id, long userId, bool admin, CancellationToken ct)
        {
            if (userId <= 0) return (false, false, false);
            if (kind == "pansion" || kind == "school")
            {
                var service = new StaySchoolReserveCompletion(context);
                var scope = await service.ScopeAsync(kind, id);
                if (!scope.Exists) return (false, false, false);
                var read = admin || await service.OwnsVenueAsync(kind, scope.VenueId, userId);
                return (true, read, read && scope.CanComplete);
            }
            if (kind == "clinic")
            {
                var r = await context.ClinicReserves.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new { x.ClinicId, x.Clinic.OwnerId, x.AssigneeUserId, x.IsReserved, x.IsCancel, x.DoneDate, x.DoDate, x.Status }).FirstOrDefaultAsync(ct);
                if (r == null) return (false, false, false);
                var staff = r.AssigneeUserId == userId && await context.ClinicUsers.AsNoTracking().AnyAsync(u =>
                    u.ClinicId == r.ClinicId && u.UserId == userId && u.Active && !u.Deleted && u.UserAccept == true, ct);
                var read = admin || r.OwnerId == userId || staff;
                return (true, read, read && r.Status != 2 && r.IsReserved && !r.IsCancel && !r.DoneDate.HasValue && r.DoDate <= DateTime.Now);
            }
            if (kind == "coach")
            {
                var r = await context.CoachReserves.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new { x.CoachId, x.Coach.OwnerId, x.AssigneeUserId, x.IsReserved, x.IsCancel, x.DoneDate, x.DoDate, x.Status }).FirstOrDefaultAsync(ct);
                if (r == null) return (false, false, false);
                var staff = r.AssigneeUserId == userId && await context.CoachUsers.AsNoTracking().AnyAsync(u =>
                    u.CoachId == r.CoachId && u.UserId == userId && u.Active && !u.Deleted && u.UserAccept == true, ct);
                var read = admin || r.OwnerId == userId || staff;
                return (true, read, read && r.Status != 2 && r.IsReserved && !r.IsCancel && !r.DoneDate.HasValue && r.DoDate <= DateTime.Now);
            }
            if (kind == "groomer")
            {
                var r = await context.GroomerReserves.AsNoTracking().Where(x => x.Id == id)
                    .Select(x => new { x.GroomerId, x.Groomer.OwnerId, x.AssigneeUserId, x.IsReserved, x.IsCancel, x.DoneDate, x.DoDate, x.Status }).FirstOrDefaultAsync(ct);
                if (r == null) return (false, false, false);
                var staff = r.AssigneeUserId == userId && await context.GroomerUsers.AsNoTracking().AnyAsync(u =>
                    u.GroomerId == r.GroomerId && u.UserId == userId && u.Active && !u.Deleted && u.UserAccept == true, ct);
                var read = admin || r.OwnerId == userId || staff;
                return (true, read, read && r.Status != 2 && r.IsReserved && !r.IsCancel && !r.DoneDate.HasValue && r.DoDate <= DateTime.Now);
            }

            return (false, false, false);
        }
    }
}
