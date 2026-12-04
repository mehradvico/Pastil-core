using Application.Common.Dto.Result;
using Application.Common.PostCommit;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.ClinicSrvs.ClinicReserveSrv.Iface;
using Application.Services.CoachSrvs.CoachReserveSrv;
using Application.Services.CoachSrvs.CoachReserveSrv.Iface;
using Application.Services.GroomerSrvs.GroomerReserveSrv;
using Application.Services.GroomerSrvs.GroomerReserveSrv.Iface;
using Application.Services.PansionSrvs.PansionReserveSrv;
using Application.Services.PansionSrvs.PansionReserveSrv.Iface;
using Application.Services.SchoolSrvs.SchoolReserveSrv.Dto;
using Application.Services.SchoolSrvs.SchoolReserveSrv.Iface;
using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationCancellationSrv;

public sealed record CancellationReason(string Reason);
public sealed record CancellationDecision(long RequestId, string Reason = null);

public sealed class ReservationCancellationService(IDataBaseContext db, INoticeEventService notices, IPostCommitQueue postCommit,
    IClinicReserveApprovalService clinic, ICoachReserveApprovalService coach, IGroomerReserveApprovalService groomer,
    IPansionReserveApprovalService pansion, ISchoolReserveService school)
{
    public async Task<BaseResultDto<List<ReservationCancellationRequest>>> PendingAsync(CancellationToken ct) =>
        new(true, await db.ReservationCancellationRequests.AsNoTracking().Where(r => r.Status == ReservationCancellationCases.Pending)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).ToListAsync(ct));

    public async Task<BaseResultDto<ReservationCancellationRequest>> GetAsync(string kind, long id, long? provider, CancellationToken ct)
    {
        long? venue = provider.HasValue ? await ReservationCancellationCases.OwnedVenueAsync(db, kind, id, provider.Value, false, ct) : null;
        if (provider.HasValue && !venue.HasValue)
            return new(false, Resource.Notification.NothingFound, null);
        return new(true, await db.ReservationCancellationRequests.AsNoTracking().Where(r =>
            r.Kind == kind && r.ReserveId == id && (!venue.HasValue || r.SourceVenueId == venue))
            .OrderByDescending(r => r.Id).FirstOrDefaultAsync(ct));
    }

    public async Task<BaseResultDto> RequestAsync(string kind, long id, long provider, string reason, CancellationToken ct)
    {
        reason = reason?.Trim();
        if (provider <= 0 || id <= 0 || string.IsNullOrEmpty(reason) || reason.Length > 1000)
            return new(false, "دلیل درخواست لغو باید بین ۱ تا ۱۰۰۰ نویسه باشد.");
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await ReservationCancellationCases.LockAsync(db, kind, id, ct);
        var venue = await ReservationCancellationCases.OwnedVenueAsync(db, kind, id, provider, true, ct);
        if (!venue.HasValue)
            return new(false, Resource.Notification.NothingFound);
        var pending = await ReservationCancellationCases.Open(db, kind, id).AsNoTracking().SingleOrDefaultAsync(ct);
        if (pending != null)
            return pending.SourceVenueId == venue.Value ? new BaseResultDto<ReservationCancellationRequest>(true, pending)
                : new BaseResultDto(false, "درخواست پیشین این رزرو باید توسط مدیر تعیین تکلیف شود.");
        if (!await ReservationCancellationCases.EligibleAsync(db, kind, id, venue.Value, true, ct))
            return new(false, ReservationCancellationCases.IneligibleMessage);
        var request = new ReservationCancellationRequest
        {
            Kind = kind, ReserveId = id, SourceVenueId = venue.Value, ProviderUserId = provider, Reason = reason, CreatedAt = DateTime.Now
        };
        db.ReservationCancellationRequests.Add(request);
        await db.SaveChangesAsync(ct);

        postCommit.Activate();
        try
        {
            var notice = await notices.CreateAsync(new NoticeCreateDto
            {
                Label = "ReservationCancellation.Pending", ReferenceType = kind + "Reserve", ReferenceId = id, ActorUserId = provider,
                DeduplicationKey = $"ReservationCancellation.Pending:{request.Id}",
                Metadata = new Dictionary<string, string>
                {
                    ["reserveId"] = id.ToString(), ["reason"] = reason.Replace('{', '〔').Replace('}', '〕'), ["url"] = $"/admin/{kind}reserve/detail-{id}",
                    ["kind"] = kind switch { "clinic" => "کلینیک", "coach" => "مربی", "groomer" => "آرایشگاه", "pansion" => "پانسیون", _ => "مدرسه" }
                }
            });
            if (!notice.IsSuccess) return new(false, "ثبت اعلان درخواست لغو برای مدیر انجام نشد.");
            await tx.CommitAsync(ct);
            postCommit.Flush();
        }
        finally
        {
            postCommit.Clear();
            postCommit.Deactivate();
        }
        return new BaseResultDto<ReservationCancellationRequest>(true, "درخواست لغو برای بررسی مدیر ثبت شد.", request);
    }

    public async Task<BaseResultDto> DecideAsync(string kind, long id, long admin, CancellationDecision decision, bool approve, CancellationToken ct)
    {
        var reason = decision?.Reason?.Trim();
        if (admin <= 0 || decision == null || decision.RequestId <= 0 || reason?.Length > 1000 || !approve && string.IsNullOrEmpty(reason))
            return new(false, "شناسه درخواست و دلیل تصمیم را بررسی کنید.");
        if (!approve) return await RejectAsync(kind, id, decision.RequestId, admin, reason, ct);
        // The legacy service validates this same request again under its reservation lock before changing anything.
        var request = await db.ReservationCancellationRequests.AsNoTracking().SingleOrDefaultAsync(r =>
            r.Id == decision.RequestId && r.Kind == kind && r.ReserveId == id, ct);
        if (request == null) return new(false, Resource.Notification.NothingFound);
        if (string.IsNullOrEmpty(reason)) reason = request.Reason;
        var approval = new CancellationApproval(request.Id, admin, reason);
        var result = kind switch
        {
            "clinic" => await clinic.CancelByAdminAsync(id, reason, true, ct, approval),
            "coach" => await coach.CancelByAdminAsync(id, reason, true, ct, approval),
            "groomer" => await groomer.CancelByAdminAsync(id, reason, true, ct, approval),
            "pansion" => await pansion.CancelByOwnerAsync(id, reason, null, ct, approval),
            "school" => await school.UpdateCancelDto(new SchoolReserveCancelDto { Id = id, IsCancel = true, CancelDetail = reason }, approval),
            _ => new BaseResultDto(false, Resource.Notification.NothingFound)
        };
        if (!result.IsSuccess) return result;
        return new BaseResultDto<ReservationCancellationRequest>(true, await db.ReservationCancellationRequests.AsNoTracking()
            .SingleAsync(r => r.Id == request.Id, ct));
    }

    private async Task<BaseResultDto> RejectAsync(string kind, long id, long requestId, long admin, string reason, CancellationToken ct)
    {
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await ReservationCancellationCases.LockAsync(db, kind, id, ct);
        var request = await db.ReservationCancellationRequests.AsTracking().SingleOrDefaultAsync(r =>
            r.Id == requestId && r.Kind == kind && r.ReserveId == id, ct);
        if (request == null) return new(false, Resource.Notification.NothingFound);
        if (request.Status == "rejected") return new BaseResultDto<ReservationCancellationRequest>(true, request);
        if (request.Status != ReservationCancellationCases.Pending) return new(false, ReservationCancellationCases.ClosedMessage);
        await RenewDeadlineAsync(kind, id, request.SourceVenueId, ct);
        await ReservationCancellationCases.RecordDecisionAsync(db, request, false, admin, reason, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new BaseResultDto<ReservationCancellationRequest>(true, request);
    }

    private static DateTime LaterDeadline(DateTime? current, DateTime renewed) =>
        current.HasValue && current.Value > renewed ? current.Value : renewed;

    private async Task RenewDeadlineAsync(string kind, long id, long venueId, CancellationToken ct)
    {
        var now = DateTime.Now;
        switch (kind)
        {
            case "clinic":
                var c = await db.ClinicReserves.AsTracking().SingleOrDefaultAsync(r => r.Id == id && r.ClinicId == venueId &&
                    r.OwnerDecision == 1 && r.IsReserved && !r.IsCancel && !r.Permitted && r.DoneDate == null, ct);
                if (c != null) c.OwnerApprovalDeadline = LaterDeadline(c.OwnerApprovalDeadline, ClinicReserveRules.Deadline(now, c.DoDate));
                break;
            case "coach":
                var t = await db.CoachReserves.AsTracking().SingleOrDefaultAsync(r => r.Id == id && r.CoachId == venueId &&
                    r.OwnerDecision == 1 && r.IsReserved && !r.IsCancel && !r.Permitted && r.DoneDate == null, ct);
                if (t != null) t.OwnerApprovalDeadline = LaterDeadline(t.OwnerApprovalDeadline, CoachReserveRules.Deadline(now, t.DoDate));
                break;
            case "groomer":
                var g = await db.GroomerReserves.AsTracking().SingleOrDefaultAsync(r => r.Id == id && r.GroomerId == venueId &&
                    r.OwnerDecision == 1 && r.IsReserved && !r.IsCancel && !r.Permitted && r.DoneDate == null, ct);
                if (g != null) g.OwnerApprovalDeadline = LaterDeadline(g.OwnerApprovalDeadline, GroomerReserveRules.Deadline(now, g.DoDate));
                break;
            case "pansion":
                var p = await db.PansionReserves.AsTracking().SingleOrDefaultAsync(r => r.Id == id && r.PansionId == venueId &&
                    r.OwnerDecision == 1 && r.IsReserved && !r.IsCancel && !r.Permitted && r.DoneDate == null, ct);
                if (p != null) p.OwnerApprovalDeadline = LaterDeadline(p.OwnerApprovalDeadline, PansionReserveApprovalRules.Deadline(now, PansionReserveService.ReserveStartAt(p)));
                break;
        }
    }
}
