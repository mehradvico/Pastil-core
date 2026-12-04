using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.CoachSrvs.CoachReserveSrv;
using Application.Services.GroomerSrvs.GroomerReserveSrv;
using Application.Services.PansionSrvs.PansionOwnershipSrv;
using Application.Services.PansionSrvs.PansionReserveSrv;
using Application.Services.SchoolSrvs.SchoolCourseSrv;
using Application.Services.SchoolSrvs.SchoolOwnershipSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationCancellationSrv;

public record CancellationApproval(long RequestId, long AdminId, string Reason);

public static class ReservationCancellationCases
{
    public const string Pending = "pending";
    public const string LastPackageMessage = "آخرین بستهٔ رزرو را نمی‌توان حذف کرد. برای لغو کل رزرو، پیش از شروع نوبت «درخواست لغو» را ثبت کنید. اگر زمان نوبت گذشته است، با مدیر هماهنگ کنید.";
    public const string ClosedMessage = "این درخواست دیگر در انتظار بررسی نیست.";
    public const string IneligibleMessage = "درخواست لغو فقط برای رزرو پرداخت‌شده‌ای که خدمت آن شروع یا تسویه نشده است قابل بررسی است.";

    public static Task LockAsync(IDataBaseContext db, string kind, long id, CancellationToken ct = default) =>
        db.AcquireTransactionLockAsync($"reserve-edit:{kind}:{id}", cancellationToken: ct);

    public static IQueryable<ReservationCancellationRequest> Open(IDataBaseContext db, string kind, long id) =>
        db.ReservationCancellationRequests.Where(r => r.Kind == kind && r.ReserveId == id && r.Status == Pending);

    // The caller holds the reservation's edit lock and commits the cancellation and its case together.
    public static Task CloseForCancellationAsync(IDataBaseContext db, string kind, long id, CancellationToken ct = default)
    {
        var now = DateTime.Now;
        return Open(db, kind, id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, "cancelled")
            .SetProperty(r => r.DecidedAt, now), ct);
    }

    public static Task<long?> OwnedVenueAsync(IDataBaseContext db, string kind, long id, long userId, bool writing, CancellationToken ct) =>
        kind switch
        {
            "clinic" => db.ClinicReserves.Where(r => r.Id == id && r.Clinic.OwnerId == userId)
                .Select(r => (long?)r.ClinicId).SingleOrDefaultAsync(ct),
            "coach" => db.CoachReserves.Where(r => r.Id == id && r.Coach.OwnerId == userId)
                .Select(r => (long?)r.CoachId).SingleOrDefaultAsync(ct),
            "groomer" => db.GroomerReserves.Where(r => r.Id == id && r.Groomer.OwnerId == userId)
                .Select(r => (long?)r.GroomerId).SingleOrDefaultAsync(ct),
            "pansion" => new PansionOwnershipService(db).PansionOfReserveAsync(id, userId, writing),
            "school" => new SchoolOwnershipService(db).SchoolOfReserveAsync(id, userId, writing),
            _ => Task.FromResult<long?>(null)
        };

    public static async Task<bool> EligibleAsync(IDataBaseContext db, string kind, long id, long venueId, bool beforeStart, CancellationToken ct)
    {
        var now = DateTime.Now;
        if (kind != "school")
        {
            await db.AcquireTransactionLockAsync($"reservation-automation:{kind}:{id}", cancellationToken: ct);
            if (await db.ReservationAutomationFacts.AnyAsync(f => f.Kind == kind && f.ReserveId == id &&
                    (f.StartedAt != null || f.HandoverAt != null || f.CustomerCompletedAt != null), ct))
                return false;
        }
        switch (kind)
        {
            case "clinic":
                return await db.ClinicReserves.AnyAsync(r => r.Id == id && r.ClinicId == venueId && r.IsReserved && !r.IsCancel && !r.Permitted &&
                    r.Status == (int)ClinicReserveStatusEnum.Paid && r.DoneDate == null && r.CallStartDate == null &&
                    (!beforeStart || r.DoDate > now), ct);
            case "coach":
                return await db.CoachReserves.AnyAsync(r => r.Id == id && r.CoachId == venueId && r.IsReserved && !r.IsCancel && !r.Permitted &&
                    r.Status == (int)CoachReserveStatusEnum.Paid && r.DoneDate == null && r.CallStartDate == null &&
                    (!beforeStart || r.DoDate > now) && !db.CoachTrainingSessions.Any(s =>
                        s.CoachReserveId == r.Id && s.CompletedAtUtc != null), ct);
            case "groomer":
                return await db.GroomerReserves.AnyAsync(r => r.Id == id && r.GroomerId == venueId && r.IsReserved && !r.IsCancel && !r.Permitted &&
                    r.Status == (int)GroomerReserveStatusEnum.Paid && r.DoneDate == null && (!beforeStart || r.DoDate > now), ct);
            case "pansion":
                var stay = await db.PansionReserves.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.PansionId == venueId && r.IsReserved &&
                    !r.IsCancel && !r.Permitted && r.DoneDate == null && r.StatusId == (long)PansionReserveStatusEnum.PansionReserveState_Paid &&
                    !db.PansionStayEvents.Any(e => e.PansionReserveId == r.Id), ct);
                return stay != null && (!beforeStart || PansionReserveService.ReserveStartAt(stay) > now);
            case "school":
                var registration = await db.SchoolReserves.Where(r => r.Id == id && r.SchoolCourse.SchoolId == venueId && r.IsReserved && !r.IsCancel && !r.Permitted &&
                    r.DoneDate == null && r.StatusId == (int)SchoolReserveStatusEnum.Paid &&
                    !db.SchoolAttendances.Any(a => a.SchoolReserveId == r.Id && a.Present) &&
                    !db.SchoolProgresses.Any(p => p.SchoolReserveId == r.Id))
                    .Select(r => new { r.ScheduledAt, r.SchoolCourseId }).FirstOrDefaultAsync(ct);
                if (registration == null || !beforeStart) return registration != null;
                if (registration.ScheduledAt.HasValue) return registration.ScheduledAt > now;
                return !await SchoolCourseRules.HasStartedAsync(db, registration.SchoolCourseId, now);
            default:
                return false;
        }
    }

    // Returning a result ends the operation (including idempotent success). A null result authorizes
    // the existing cancellation service to proceed; its own transaction persists or rolls back all changes.
    public static async Task<BaseResultDto> PrepareApprovalAsync(IDataBaseContext db, string kind, long id,
        CancellationApproval approval, CancellationToken ct)
    {
        var request = await db.ReservationCancellationRequests.AsTracking().SingleOrDefaultAsync(r =>
            r.Id == approval.RequestId && r.Kind == kind && r.ReserveId == id, ct);
        if (request == null) return new(false, Resource.Notification.NothingFound);
        if (request.Status == "approved") return new(true);
        if (request.Status != Pending) return new(false, ClosedMessage);
        if (!await EligibleAsync(db, kind, id, request.SourceVenueId, false, ct)) return new(false, IneligibleMessage);
        await RecordDecisionAsync(db, request, true, approval.AdminId, approval.Reason, ct);
        return null;
    }

    public static async Task RecordDecisionAsync(IDataBaseContext db, ReservationCancellationRequest request, bool approve,
        long adminId, string reason, CancellationToken ct)
    {
        var now = DateTime.Now;
        request.Status = approve ? "approved" : "rejected";
        request.DecidedAt = now;
        request.DecidedByUserId = adminId;
        request.DecisionReason = reason;
        var patternId = await db.PushPatterns.Where(p => p.PushType.Label == nameof(PushTypeEnum.PushReservationCancellationDecision) &&
            p.IsActive && !db.PushSettings.Any(s => s.PushPatternId == p.Id && !s.IsEnabled))
            .Select(p => (long?)p.Id).FirstOrDefaultAsync(ct);
        if (!patternId.HasValue) return;
        var title = approve ? "درخواست لغو رزرو تأیید شد" : "درخواست لغو رزرو رد شد";
        var url = $"/center-reservation/{request.Kind}/{request.ReserveId}";
        db.PushNotifications.Add(new PushNotification
        {
            UserId = request.ProviderUserId, PushPatternId = patternId.Value, CreateDate = now,
            Title = title, Body = reason, Url = url, Token1 = title, Token2 = reason, Token3 = url
        });
    }
}
