using Application.Common.Interface;
using Application.Services.PastilClubSrvs.YaldaSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Areas.EndUser.Controllers;

[Area("EndUser")]
[Route("api/[area]/[controller]")]
[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ClubYaldaController(IClubYaldaService service, ICurrentUserHelper currentUser) : ControllerBase
{
    public sealed record RequestDto(Guid SessionId, int Slice = 0);

    /// <summary>وضعیت دعوت‌های یلدایی کاربر جاری و تعداد دعوت موفق تا هندوانهٔ بعدی</summary>
    [HttpGet("referrals")]
    public async Task<IActionResult> Referrals([FromQuery] int page, [FromQuery] int pageSize, CancellationToken cancellationToken) =>
        Ok(await service.ReferralsAsync(currentUser.CurrentUser.UserId, page, pageSize, cancellationToken));

    /// <summary>نمایش یا ادامهٔ فرصت مصرف‌نشدهٔ شب یلدا برای حساب جاری</summary>
    [HttpPost("open")]
    public async Task<IActionResult> Open(RequestDto request, CancellationToken cancellationToken) =>
        Ok(await service.OpenAsync(currentUser.CurrentUser.UserId, request.SessionId, cancellationToken));

    /// <summary>بستن مودال در بازدید جاری بدون مصرف فرصت</summary>
    [HttpPost("dismiss")]
    public async Task<IActionResult> Dismiss(RequestDto request, CancellationToken cancellationToken) =>
        Ok(await service.DismissAsync(currentUser.CurrentUser.UserId, request.SessionId, cancellationToken));

    /// <summary>انتخاب قاچ و اعمال همان‌زمان جایزه در کلاب کاربر</summary>
    [HttpPost("draw")]
    public async Task<IActionResult> Draw(RequestDto request, CancellationToken cancellationToken) =>
        Ok(await service.DrawAsync(currentUser.CurrentUser.UserId, request.SessionId, request.Slice, cancellationToken));
}
