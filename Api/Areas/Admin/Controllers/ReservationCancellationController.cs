using Application.Common.Interface;
using Application.Services.ReservationCancellationSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers;

/// <summary>درخواست‌های لغو رزرو مراکز</summary>
[Area("Admin"), Route("api/[area]/[controller]"), ApiController, Authorize(Policy = global::Api.Authorization.PolicyNames.AdminOnly)]
public sealed class ReservationCancellationController(ReservationCancellationService service, ICurrentUserHelper current) : ControllerBase
{
    /// <summary>مشاهده درخواست‌های در انتظار بررسی</summary>
    [HttpGet("Pending")]
    public async Task<IActionResult> Pending(CancellationToken ct) => Ok(await service.PendingAsync(ct));

    /// <summary>مشاهده درخواست لغو یک رزرو</summary>
    [HttpGet("{kind}/{id:long}")]
    public async Task<IActionResult> Get(string kind, long id, CancellationToken ct) =>
        Ok(await service.GetAsync(kind, id, null, ct));

    /// <summary>تأیید لغو رزرو</summary>
    [HttpPut("{kind}/{id:long}/approve")]
    public async Task<IActionResult> Approve(string kind, long id, CancellationDecision dto, CancellationToken ct) =>
        Ok(await service.DecideAsync(kind, id, current.CurrentUser.UserId, dto, true, ct));

    /// <summary>لغو رزرو بابت عدم حضور مشتری، بدون استرداد و ارسال اعلان</summary>
    [HttpPut("{kind}/{id:long}/no-show")]
    public async Task<IActionResult> NoShow(string kind, long id, CancellationReason dto, CancellationToken ct) =>
        Ok(await service.CancelForNoShowAsync(kind, id, current.CurrentUser.UserId, dto?.Reason, ct));

    /// <summary>رد درخواست لغو و ثبت دلیل</summary>
    [HttpPut("{kind}/{id:long}/reject")]
    public async Task<IActionResult> Reject(string kind, long id, CancellationDecision dto, CancellationToken ct) =>
        Ok(await service.DecideAsync(kind, id, current.CurrentUser.UserId, dto, false, ct));
}
