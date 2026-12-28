using System.Globalization;
using System.Text.Encodings.Web;
using Application.Services.Setting.AppReleases;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [AllowAnonymous]
    [Route("api/AndroidRelease")]
    public sealed class AndroidReleaseController(IConfiguration configuration, AppReleaseService releases) : ControllerBase
    {
        /// <summary>Returns the current public Android release, if one has been published.</summary>
        [HttpGet]
        [ProducesResponseType(typeof(AndroidReleaseInfo), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
        public async Task<IActionResult> Get(CancellationToken ct)
        {
            var info = await CurrentRelease(ct);
            if (info != null) return Ok(info);
            return configuration.GetSection("AndroidRelease").Exists()
                ? StatusCode(StatusCodes.Status503ServiceUnavailable) : NoContent();
        }

        [HttpGet("Invite")]
        public async Task<IActionResult> Invite([FromQuery] string? @ref, CancellationToken ct)
        {
            var release = await CurrentRelease(ct);
            if (release?.InvitationsEnabled != true)
            {
                return NotFound();
            }
            return InvitationPage(release, @ref);
        }

        [HttpGet("NativeInvite")]
        public async Task<IActionResult> NativeInvite([FromQuery] string? @ref, CancellationToken ct)
        {
            var release = await CurrentRelease(ct);
            return release == null ? NotFound() : InvitationPage(release, @ref);
        }

        [HttpGet("/.well-known/assetlinks.json")]
        public IActionResult AndroidAppLinks() => Ok(new[]
        {
            new
            {
                relation = new[] { "delegate_permission/common.handle_all_urls" },
                target = new
                {
                    @namespace = "android_app",
                    package_name = "pet.pastil.app",
                    sha256_cert_fingerprints = new[] { "B7:93:2D:28:FA:97:00:D5:C8:18:E1:CC:34:AB:CC:55:71:32:75:B8:4F:59:20:DE:6E:96:7C:C4:E0:60:23:B0" }
                }
            }
        });

        private IActionResult InvitationPage(AndroidReleaseInfo release, string? referral)
        {
            var code = referral?.Trim();
            if (code is not { Length: 7 } || code.Any(ch => ch is < '0' or > '9'))
            {
                return BadRequest();
            }

            Response.Headers["Cache-Control"] = "no-store";
            Response.Headers["Referrer-Policy"] = "no-referrer";
            Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'";

            var download = HtmlEncoder.Default.Encode(release.DownloadUrl);
            var registration = HtmlEncoder.Default.Encode($"intent://app.pastil.pet/ref={code}#Intent;scheme=https;package=pet.pastil.app;S.browser_fallback_url={Uri.EscapeDataString(release.DownloadUrl)};end");
            return Content($$"""
                <!doctype html>
                <html lang="fa" dir="rtl">
                <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>دعوت به پاستیل</title>
                <style>
                :root{color-scheme:light dark}
                body{font-family:system-ui,sans-serif;line-height:1.75;margin:0}
                main{max-width:28rem;margin:10vh auto;padding:1.25rem}
                a{display:block;margin-block:1rem;padding:.7rem 1rem;border-radius:.75rem;border:1px solid;text-align:center}
                </style>
                </head>
                <body><main>
                <h1>دعوت به پاستیل</h1>
                <p>کد معرف شما <bdi dir="ltr">{{code}}</bdi></p>
                <p>اگر پاستیل را دارید، «ادامه در اپ پاستیل» را بزنید. برای نصب، ابتدا فایل اندروید را دانلود کنید و بعد از نصب به همین صفحه برگردید.</p>
                <a href="{{registration}}">ادامه در اپ پاستیل</a>
                <a href="{{download}}" rel="noreferrer">دانلود اپ اندروید</a>
                </main></body></html>
                """, "text/html; charset=utf-8");
        }

        private async Task<AndroidReleaseInfo?> CurrentRelease(CancellationToken ct)
        {
            var section = configuration.GetSection("AndroidRelease");
            var configured = ReadRelease(section);
            var published = await releases.LatestAndroidAsync(ct);
            if (published?.VersionCode is not int code || configured?.VersionCode > code) return configured;
            return new AndroidReleaseInfo(code, published.VersionName, AppReleaseService.AndroidDownloadUrl,
                bool.TryParse(section["InvitationsEnabled"], out var enabled) && enabled);
        }

        private static AndroidReleaseInfo? ReadRelease(IConfigurationSection release)
        {
            var versionName = release["VersionName"]?.Trim();
            if (!long.TryParse(release["VersionCode"], NumberStyles.None, CultureInfo.InvariantCulture, out var versionCode)
                || versionCode < 1
                || string.IsNullOrWhiteSpace(versionName)
                || !Uri.TryCreate(release["DownloadUrl"]?.Trim(), UriKind.Absolute, out var download)
                || download.Scheme != Uri.UriSchemeHttps
                || string.IsNullOrEmpty(download.Host)
                || download.UserInfo.Length != 0)
            {
                return null;
            }

            return new AndroidReleaseInfo(versionCode, versionName, AppReleaseService.AndroidDownloadUrl,
                bool.TryParse(release["InvitationsEnabled"], out var enabled) && enabled);
        }

        public sealed record AndroidReleaseInfo(long VersionCode, string VersionName, string DownloadUrl,
            bool InvitationsEnabled)
        {
            public bool SupportsNativeInvite => true;
        }
    }
}
