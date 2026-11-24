using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Services.PansionSrvs.PansionReserveSrv;
using Application.Services.ReserveRescheduleSrv;
using Application.Services.SchoolSrvs.SchoolCourseSrv;
using Entities.Entities.PansionField;
using Entities.Entities.SchoolField;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ReserveCompleteSrv;

public partial class StaySchoolReserveCompletion
{
    private VenueRescheduleWorkflow<object> Changes(string kind) => new(
        _context, kind, TimeSpan.Zero,
        new("برای این رزرو امکان پیشنهاد زمان جدید وجود ندارد.", Resource.Notification.ClinicReserveRescheduleSameTime,
            Resource.Notification.ClinicReserveTimeInPast),
        id => LoadScheduleAsync(kind, id),
        (id, booker, owner) => booker.HasValue ? BookerScheduleAsync(kind, id, booker.Value) : GetAsync(kind, id, owner),
        _logger);

    public Task<BaseResultDto<object>> RescheduleAsync(string kind, long id, long actor, StaySchoolRescheduleDto dto) =>
        dto == null || kind is not ("pansion" or "school")
            ? Task.FromResult(Fail(Resource.Notification.InvalidData))
            : Changes(kind).ProposeAsync(id, dto.NewDate, actor, dto.NewStartTime);

    public Task<BaseResultDto<object>> DecideRescheduleAsync(string kind, long id, long proposalId, long bookerId, bool accept) =>
        kind is "pansion" or "school"
            ? Changes(kind).DecideAsync(id, proposalId, bookerId, accept)
            : Task.FromResult(Fail(Resource.Notification.InvalidData));

    public async Task<BaseResultDto<PendingRescheduleDto>> GetPendingForBookerAsync(string kind, long id, long bookerId)
    {
        var booking = await LoadScheduleAsync(kind, id);
        if (booking == null || bookerId <= 0 || booking.BookerId != bookerId)
            return new(false, Resource.Notification.NothingFound, null);
        var pending = await Changes(kind).PendingAsync(id, booking.CurrentStart, booking.Active);
        return new(true, pending);
    }

    private async Task<BaseResultDto<object>> BookerScheduleAsync(string kind, long id, long bookerId)
    {
        var booking = await LoadScheduleAsync(kind, id);
        if (booking == null || bookerId <= 0 || booking.BookerId != bookerId)
            return Fail(Resource.Notification.NothingFound);
        var pending = await Changes(kind).PendingAsync(id, booking.CurrentStart, booking.Active);
        return new(true, new { booking.CurrentStart, PendingReschedule = pending });
    }

    private Task<VenueRescheduleBooking> LoadScheduleAsync(string kind, long id) => kind switch
    {
        "pansion" => LoadPansionScheduleAsync(id),
        "school" => LoadSchoolScheduleAsync(id),
        _ => Task.FromResult<VenueRescheduleBooking>(null)
    };

    private sealed record BookingWindow(DateTime Start, DateTime End)
    {
        public TimeSpan Duration => End - Start;
        public bool Overlaps(DateTime start, DateTime end) => Start < end && End > start;
    }

    private static BookingWindow PansionWindow(DateTime? from, DateTime? to, DateTime? day, string fromHour, string toHour)
    {
        if (from.HasValue && to.HasValue && from.Value.Date < to.Value.Date)
            return new(from.Value.Date, to.Value.Date);
        if (day.HasValue && PansionReserveRules.TryParseHour(fromHour, out var start)
            && PansionReserveRules.TryParseHour(toHour, out var end) && end > start)
            return new(day.Value.Date + start, day.Value.Date + end);
        return null;
    }

    private static DateTime? AtHour(DateTime day, string value) =>
        PansionReserveRules.TryParseHour(value, out var hour) && hour < TimeSpan.FromDays(1) ? day.Date + hour : null;

    private async Task<VenueRescheduleBooking> LoadPansionScheduleAsync(long id)
    {
        var r = await _context.PansionReserves.AsNoTracking().Include(x => x.Pansion).SingleOrDefaultAsync(x => x.Id == id);
        if (r == null) return null;
        var window = PansionWindow(r.FromDate, r.ToDate, r.SchoolCreateDate, r.StartTime, r.EndTime);
        var overnight = r.FromDate.HasValue && r.ToDate.HasValue;
        var active = r.IsReserved && !r.IsCancel && r.DoneDate == null && r.StatusId != (long)PansionReserveStatusEnum.PansionReserveState_Complete
            && window != null && !await _context.Trips.AnyAsync(t => t.PansionReserveId == id && t.TripStatusId != (long)TripStatusEnum.TripStatus_Canceled);

        DateTime? ResolveStart(DateTime date, string hour)
        {
            if (overnight) return date.Date;
            if (!string.IsNullOrWhiteSpace(hour)) return AtHour(date, hour);
            return date.Date + window.Start.TimeOfDay;
        }

        async Task<(string Error, long? SlotId)> CheckAsync(DateTime start)
        {
            var end = start + window.Duration;
            if (!overnight && (start.Date != end.Date ||
                !PansionReserveRules.IsWithinWorkingHours(r.Pansion.OpenHour, r.Pansion.CloseHour, start.TimeOfDay, end.TimeOfDay)))
                return (string.Format(Resource.Pattern.PansionOutsideWorkingHours, r.Pansion.OpenHour, r.Pansion.CloseHour), null);
            var fromDay = start.Date;
            var toDay = end.Date;
            var others = await _context.PansionReserves.AsNoTracking()
                .Where(x => x.Id != id && x.UserPetId == r.UserPetId && x.IsReserved && !x.IsCancel
                    && ((x.FromDate < end && x.ToDate > start) || (x.SchoolCreateDate >= fromDay && x.SchoolCreateDate <= toDay)))
                .Select(x => new { x.FromDate, x.ToDate, x.SchoolCreateDate, x.StartTime, x.EndTime }).ToListAsync();
            var busy = others.Any(x => PansionWindow(x.FromDate, x.ToDate, x.SchoolCreateDate, x.StartTime, x.EndTime)?.Overlaps(start, end) == true);
            return (busy ? Resource.Notification.HaveBeenReserved : null, null);
        }

        async Task MoveAsync(DateTime start, long? slot, DateTime now)
        {
            var end = start + window.Duration;
            var deadline = PansionReserveApprovalRules.IsPending(r.OwnerDecision) ? PansionReserveApprovalRules.Deadline(now, start) : r.OwnerApprovalDeadline;
            var row = _context.PansionReserves.Where(x => x.Id == id);
            if (overnight)
                await row.ExecuteUpdateAsync(set => set.SetProperty(x => x.FromDate, start).SetProperty(x => x.ToDate, end)
                    .SetProperty(x => x.OwnerApprovalDeadline, deadline));
            else
            {
                var startTime = start.ToString("HH:mm", CultureInfo.InvariantCulture);
                var endTime = end.ToString("HH:mm", CultureInfo.InvariantCulture);
                await row.ExecuteUpdateAsync(set => set.SetProperty(x => x.SchoolCreateDate, start.Date)
                    .SetProperty(x => x.StartTime, startTime).SetProperty(x => x.EndTime, endTime).SetProperty(x => x.OwnerApprovalDeadline, deadline));
            }
        }

        return new(r.BookerId, window?.Start, active, actor => OwnsVenueAsync("pansion", r.PansionId, actor, true),
            CheckAsync, MoveAsync, () => Task.CompletedTask) { ResolveStart = ResolveStart };
    }

    private static List<BookingWindow> SchoolWindows(SchoolReserve reserve)
    {
        var course = reserve.SchoolCourse;
        var duration = TimeSpan.FromMinutes(Math.Max(1, course.SessionDurationMinutes));
        var windows = course.SchoolCourseSessions.Where(s => !s.Deleted).Select(s =>
        {
            var start = SchoolCourseRules.SessionStart(s.SessionDate, s.StartTime);
            var end = AtHour(s.SessionDate, s.EndTime);
            return new BookingWindow(start, end > start ? end.Value : start + duration);
        }).OrderBy(w => w.Start).ToList();
        if (reserve.ScheduledAt is DateTime assigned)
        {
            var individual = new BookingWindow(assigned, assigned + (windows.FirstOrDefault()?.Duration ?? duration));
            if (windows.Count == 0) windows.Add(individual);
            else windows[0] = individual;
        }
        return windows;
    }

    private async Task<VenueRescheduleBooking> LoadSchoolScheduleAsync(long id)
    {
        var r = await _context.SchoolReserves.AsNoTracking()
            .Include(x => x.SchoolCourse).ThenInclude(c => c.SchoolCourseSessions.Where(s => !s.Deleted))
            .SingleOrDefaultAsync(x => x.Id == id);
        if (r == null) return null;
        var windows = SchoolWindows(r);
        var current = windows.FirstOrDefault();
        var active = r.IsReserved && !r.IsCancel && r.DoneDate == null && r.StatusId != (int)SchoolReserveStatusEnum.Complete
            && r.StatusId != (int)SchoolReserveStatusEnum.Started && r.StatusId != (int)SchoolReserveStatusEnum.Cancelled
            && (current != null || r.SchoolCourse.CourseTypeId == (int)SchoolCourseTypeEnum.InPerson)
            && !await _context.Trips.AnyAsync(t => t.SchoolReserveId == id && t.TripStatusId != (long)TripStatusEnum.TripStatus_Canceled);

        async Task<(string Error, long? SlotId)> CheckAsync(DateTime start)
        {
            var otherSeats = SchoolCourseRules.SeatTakers(_context.SchoolReserves.AsNoTracking().Where(x => x.Id != id), DateTime.Now);
            if (r.SchoolCourse.Capacity is int capacity && await otherSeats.CountAsync(x => x.SchoolCourseId == r.SchoolCourseId) >= capacity)
                return (Resource.Notification.SchoolCourseCapacityFull, null);
            var end = start + (current?.Duration ?? TimeSpan.FromMinutes(Math.Max(1, r.SchoolCourse.SessionDurationMinutes)));
            if (windows.Skip(1).Any(w => w.Overlaps(start, end)))
                return (Resource.Notification.HaveBeenReserved, null);
            var otherCourses = await otherSeats.Where(x => x.UserPetId == r.UserPetId && x.DoneDate == null && x.StatusId != (int)SchoolReserveStatusEnum.Complete)
                .Include(x => x.SchoolCourse).ThenInclude(c => c.SchoolCourseSessions.Where(s => !s.Deleted)).ToListAsync();
            var busy = otherCourses.SelectMany(SchoolWindows).Any(w => w.Overlaps(start, end));
            return (busy ? Resource.Notification.HaveBeenReserved : null, null);
        }

        Task MoveAsync(DateTime start, long? slot, DateTime now) =>
            _context.SchoolReserves.Where(x => x.Id == id).ExecuteUpdateAsync(set => set.SetProperty(x => x.ScheduledAt, start));

        return new(r.BookerId, current?.Start, active, actor => OwnsVenueAsync("school", r.SchoolCourse.SchoolId, actor, true),
            CheckAsync, MoveAsync, () => Task.CompletedTask);
    }
}
