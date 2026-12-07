using Application.Common.Dto.Result;
using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Common.PostCommit;
using Application.Services.ClinicSrvs;
using Application.Services.ClinicSrvs.ClinicReserveSrv;
using Application.Services.ClinicSrvs.ClinicReserveSrv.Iface;
using Application.Services.CoachSrvs;
using Application.Services.CoachSrvs.CoachReserveSrv;
using Application.Services.CoachSrvs.CoachReserveSrv.Iface;
using Application.Services.GroomerSrvs.GroomerReserveSrv;
using Application.Services.GroomerSrvs.GroomerReserveSrv.Iface;
using Application.Services.PansionSrvs.PansionReserveSrv;
using Application.Services.PansionSrvs.PansionReserveSrv.Iface;
using Application.Services.ReservationReviewSrv;
using Application.Services.ReservationTransferSrv;
using Application.Services.ReserveRescheduleSrv;
using Application.Services.SchoolSrvs.SchoolCourseSrv;
using Application.Services.SchoolSrvs.SchoolReserveSrv.Dto;
using Application.Services.SchoolSrvs.SchoolReserveSrv.Iface;
using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Entities.Entities.CoachField;
using Entities.Entities.CommonField;
using Entities.Entities.GroomerField;
using Entities.Entities.PansionField;
using Entities.Entities.SchoolField;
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

    public async Task<BaseResultDto> CancelForNoShowAsync(string kind, long id, long admin, string reason, CancellationToken ct)
    {
        reason = reason?.Trim();
        if (!ReservationRefundService.ValidKind(kind) || id <= 0 || admin <= 0)
            return new(false, Resource.Notification.InvalidData);
        if (string.IsNullOrEmpty(reason) || reason.Length > 1000)
            return new(false, "دلیل ثبت عدم حضور باید بین ۱ تا ۱۰۰۰ نویسه باشد.");

        await using var tx = await db.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await ReservationCancellationCases.LockAsync(db, kind, id, ct);
        var noShows = db.Set<ReservationNoShow>();
        if (await noShows.AnyAsync(r => r.Kind == kind && r.ReserveId == id, ct))
            return new(true);

        IVenueCompletableReserve reserve = kind switch
        {
            "clinic" => await db.ClinicReserves.AsTracking().SingleOrDefaultAsync(r => r.Id == id, ct),
            "coach" => await db.CoachReserves.AsTracking().SingleOrDefaultAsync(r => r.Id == id, ct),
            "groomer" => await db.GroomerReserves.AsTracking().SingleOrDefaultAsync(r => r.Id == id, ct),
            "pansion" => await db.PansionReserves.AsTracking().SingleOrDefaultAsync(r => r.Id == id, ct),
            "school" => await db.SchoolReserves.AsTracking().Include(r => r.SchoolCourse).SingleOrDefaultAsync(r => r.Id == id, ct),
            _ => null
        };
        if (reserve == null) return new(false, Resource.Notification.NothingFound);

        (long venueId, DateTime? start, double paid, DateTime createdAt) = reserve switch
        {
            ClinicReserve r => (r.ClinicId, r.DoDate, r.PaymentPrice, r.CreateDate),
            CoachReserve r => (r.CoachId, r.DoDate, r.PaymentPrice, r.CreateDate),
            GroomerReserve r => (r.GroomerId, r.DoDate, r.PaymentPrice, r.CreateDate),
            PansionReserve r => (r.PansionId, PansionReserveService.ReserveStartAt(r), r.PaymentPrice, r.CreateDate),
            SchoolReserve r => (r.SchoolCourse?.SchoolId ?? 0, r.ScheduledAt, r.PaymentPrice, r.CreateDate),
            _ => throw new InvalidOperationException()
        };
        if (reserve.OwnerDecision is not (0 or 2) || reserve.FinalCommissionApplied ||
            !await ReservationCancellationCases.EligibleAsync(db, kind, id, venueId, false, ct))
            return new(false, "عدم حضور برای رزرو پرداخت‌شده و تأییدشده‌ای ثبت می‌شود که لغو، شروع، تکمیل یا تسویه نشده باشد.");

        var appointmentNow = VenueBookingDates.TehranNow();
        var appointmentPassed = start.HasValue ? start.Value > DateTime.MinValue && start.Value <= appointmentNow :
            reserve is SchoolReserve schoolReserve && await SchoolCourseRules.HasStartedAsync(db, schoolReserve.SchoolCourseId, appointmentNow);
        if (!appointmentPassed)
            return new(false, "ثبت عدم حضور فقط پس از رسیدن زمان شروع نوبت امکان‌پذیر است.");

        if (await db.ReservationRefundRequests.AnyAsync(r => r.Kind == kind && r.ReserveId == id && r.Status == "pending"
                && !r.SourceKey.StartsWith("PaymentRefund:"), ct))
            return new(false, "ابتدا درخواست استرداد باز این رزرو را تعیین تکلیف کنید.");
        if (await db.Set<ReservationTransferSettlement>().AnyAsync(r => r.Kind == kind && r.ReserveId == id &&
                r.CashReceivedBy != null && r.ReceivedAmount > 0, ct))
            return new(false, "برای این رزرو دریافت حضوری ثبت شده است و لغو بابت عدم حضور نیاز به بررسی مالی دارد.");

        var finance = await new TransferSettlementService(db).QuoteAsync(kind, id, paid, 0, ct);
        if (finance.PaymentPending) return new(false, TransferSettlementService.BankCheck);
        if (!double.IsFinite(finance.NetPaid)) return new(false, Resource.Notification.InvalidData);

        var now = DateTime.Now;
        var cancelDetail = $"عدم حضور مشتری — {reason}";
        reserve.IsCancel = true;
        reserve.ProviderShare = 0;
        reserve.SiteShare = finance.NetPaid;
        switch (reserve)
        {
            case ClinicReserve r:
                r.CancelDate = now; r.CancelDetail = cancelDetail; r.CancelledByBooker = false;
                await ClinicReserveReminders.RemoveAsync(db, id);
                break;
            case CoachReserve r:
                r.CancelDate = now; r.CancelDetail = cancelDetail; r.CancelledByBooker = false;
                await CoachReserveReminders.RemoveAsync(db, id);
                break;
            case GroomerReserve r:
                r.CancelDate = now; r.CancelDetail = cancelDetail; r.CancelledByBooker = false;
                break;
            case PansionReserve r:
                r.CancelDate = now; r.CancelDetail = cancelDetail;
                break;
            case SchoolReserve r:
                r.CancelDate = now; r.CancelDetail = cancelDetail;
                r.StatusId = (int)SchoolReserveStatusEnum.Cancelled;
                break;
        }

        await ReservationCancellationCases.Open(db, kind, id).ExecuteUpdateAsync(s => s
            .SetProperty(r => r.Status, "cancelled").SetProperty(r => r.DecidedAt, now)
            .SetProperty(r => r.DecidedByUserId, admin).SetProperty(r => r.DecisionReason, cancelDetail), ct);
        var proposal = await db.ReservationTimeChanges.AsTracking().SingleOrDefaultAsync(r => r.Kind == kind && r.ReserveId == id &&
            r.Status == ReservationTimeChanges.Pending, ct);
        if (proposal != null)
            await new ReservationTimeChanges(db).InvalidateAsync(proposal, ReservationTimeChanges.Expired, now, ct);

        await db.ReservationAutomationCases.Where(r => r.Kind == kind && r.ReserveId == id && r.ClosedAt == null &&
                r.Scenario != "dispute" && r.Scenario != "notice.dispute_received" && r.Scenario != "notice.resolved_customer")
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ClosedAt, now), ct);
        noShows.Add(new ReservationNoShow
        {
            Kind = kind, ReserveId = id, ReserveCreatedAt = createdAt, AdminUserId = admin,
            DecidedAt = now, Reason = reason, RetainedAmount = finance.NetPaid
        });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(true, "رزرو بابت عدم حضور مشتری لغو شد.");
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
