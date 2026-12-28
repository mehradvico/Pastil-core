using System.ComponentModel.DataAnnotations;
using Application.Services.Setting.AppReleases;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers;

/// <summary>اپلیکیشن‌ها</summary>
[Area("Admin"), Route("api/[area]/[controller]"), ApiController, Authorize]
public sealed class AppReleaseController(AppReleaseService releases) : ControllerBase
{
    /// <summary>مشاهدهٔ نسخه‌ها و یادداشت‌های انتشار</summary>
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct, string? platform = null,
        [Range(1, 10000000)] int pageIndex = 1, [Range(1, 100)] int pageSize = 20) =>
        Ok(await releases.ListAsync(platform, pageIndex, pageSize, ct));

    /// <summary>افزودن نسخه</summary>
    [HttpPost]
    public async Task<IActionResult> Post(ReleaseInput input, CancellationToken ct) =>
        Result(await releases.SaveAsync(null, input, ct));

    /// <summary>ویرایش یادداشت‌ها یا انتشار نسخه</summary>
    [HttpPut("{id:long}")]
    public async Task<IActionResult> Put(long id, ReleaseInput input, CancellationToken ct) =>
        Result(await releases.SaveAsync(id, input, ct));

    /// <summary>حذف پیش‌نویس نسخه</summary>
    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(long id, [FromQuery] int revision, CancellationToken ct) =>
        Result(await releases.DeleteDraftAsync(id, revision, ct));

    private IActionResult Result(ReleaseWriteResult result)
    {
        if (result.Error != null) return StatusCode(result.Conflict ? 409 : 400, new { message = result.Error });
        return result.Release == null ? NotFound() : Ok(result.Release);
    }
}
