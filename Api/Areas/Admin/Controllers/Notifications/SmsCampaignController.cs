using Application.Common.Interface;
using Application.Services.Setting.SmsSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Areas.Admin.Controllers;

/// <summary>کمپین پیامک</summary>
[Area("Admin"), Route("api/[area]/[controller]"), ApiController, Authorize]
public sealed class SmsCampaignController(SmsCampaignService campaigns, ICurrentUserHelper current) : ControllerBase
{
    /// <summary>تنظیمات خط و شمارش مخاطبان کمپین</summary>
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct, long? petTypeId = null, bool preview = false) =>
        Ok(await campaigns.GetOptionsAsync(current.CurrentUser.UserId, petTypeId, preview, ct));

    /// <summary>وضعیت ارسال کمپین</summary>
    [HttpGet("{requestId:guid}")]
    public async Task<IActionResult> Get(Guid requestId, CancellationToken ct) =>
        Ok(await campaigns.GetStatusAsync(current.CurrentUser.UserId, requestId, ct));

    /// <summary>فهرست کمپین‌های پیامکی یا اطلاعات یک کمپین برای ویرایش</summary>
    [HttpGet("templates/{id:guid?}")]
    public async Task<IActionResult> Get(Guid? id, CancellationToken ct) => id.HasValue
        ? Ok(await campaigns.GetSavedAsync(current.CurrentUser.UserId, id.Value, ct))
        : Ok(await campaigns.GetSavedAsync(current.CurrentUser.UserId, ct));

    /// <summary>ذخیرهٔ متن، مخاطب و زمان‌بندی کمپین پیامک</summary>
    [HttpPut("templates/{id:guid}")]
    public async Task<IActionResult> Put(Guid id, SaveSmsCampaignInput input, CancellationToken ct) =>
        Ok(await campaigns.SaveAsync(current.CurrentUser.UserId, id, input, ct));

    /// <summary>حذف کمپین و توقف ارسال خودکار آن</summary>
    [HttpDelete("templates/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, int revision, CancellationToken ct) =>
        Ok(await campaigns.DeleteAsync(current.CurrentUser.UserId, id, revision, ct));

    /// <summary>ثبت ارسال کمپین پیامک در صف کاوه‌نگار</summary>
    [HttpPost]
    public async Task<IActionResult> Post(SmsCampaignInput input, CancellationToken ct) =>
        Ok(await campaigns.QueueAsync(current.CurrentUser.UserId, input, ct));
}
