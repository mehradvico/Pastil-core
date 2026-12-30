using Application.Services.Accounting.UserPetSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers;

/// <summary>پیش‌نمایش عمومی لینک اشتراک‌گذاری شناسنامهٔ پت</summary>
[ApiController]
[AllowAnonymous]
[EnableRateLimiting("PetTagLookup")]
[Route("api/PetShare/{id:long}/{photo:guid}")]
public sealed class PetShareController(PetSharePreviewService previews) : ControllerBase
{
    /// <summary>برای پیام‌رسان‌ها تصویر اشتراکی و برای مرورگر همان پروفایل وب را باز می‌کند.</summary>
    [HttpGet]
    [HttpHead]
    [Produces("text/html")]
    public async Task<IActionResult> Profile(long id, Guid photo, CancellationToken ct)
    {
        if (await previews.FindCoverAsync(id, photo, ct) == null) return NotFound();

        Response.Headers["X-Pastil-Pet-Preview"] = "1";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.CacheControl = "no-store";
        if (HttpMethods.IsHead(Request.Method)) return Ok();

        var link = $"https://api.pastil.pet/api/PetShare/{id}/{photo:N}";
        var image = $"{link}/photo.jpg";
        var profile = $"https://app.pastil.pet/pethistory{id}";
        var nonce = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(18));
        Response.Headers["Content-Security-Policy"] =
            $"default-src 'none'; script-src 'nonce-{nonce}'; img-src https://api.pastil.pet; base-uri 'none'; frame-ancestors 'none'";
        // The snapshot is a URL fragment. It remains in the browser, including during navigation.
        return Content($$"""
            <!doctype html>
            <html lang="fa" dir="rtl">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>شناسنامهٔ پت در پاستیل</title>
              <meta property="og:type" content="website">
              <meta property="og:site_name" content="پاستیل">
              <meta property="og:title" content="شناسنامهٔ پت در پاستیل">
              <meta property="og:description" content="برای دیدن عکس و مشخصات پت، پروفایل را باز کنید.">
              <meta property="og:url" content="{{link}}">
              <meta property="og:image" content="{{image}}">
              <meta property="og:image:secure_url" content="{{image}}">
              <meta property="og:image:type" content="image/jpeg">
              <meta property="og:image:alt" content="عکس پروفایل پت">
              <meta name="twitter:card" content="summary_large_image">
              <meta name="twitter:image" content="{{image}}">
              <script nonce="{{nonce}}">
                if (location.hash.startsWith('#d=')) location.replace('{{profile}}' + location.hash);
              </script>
            </head>
            <body>
              <h1>شناسنامهٔ پت در پاستیل</h1>
              <img src="{{image}}" alt="عکس پروفایل پت" width="300">
              <p>برای مشاهدهٔ مشخصات، لینک کامل اشتراک‌گذاری را باز کنید.</p>
            </body>
            </html>
            """, "text/html; charset=utf-8");
    }

    /// <summary>عکس بندانگشتی سازگار با پیش‌نمایش پیام‌رسان‌ها</summary>
    [HttpGet("photo.jpg")]
    [HttpHead("photo.jpg")]
    [OutputCache(Duration = 300)]
    public async Task<IActionResult> Photo(long id, Guid photo, CancellationToken ct)
    {
        var jpeg = await previews.ReadJpegAsync(id, photo, ct);
        if (jpeg == null) return NotFound();
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return File(jpeg, "image/jpeg");
    }
}
