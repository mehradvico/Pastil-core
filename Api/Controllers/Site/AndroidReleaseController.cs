using System.Globalization;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [AllowAnonymous]
    [Route("api/AndroidRelease")]
    public sealed class AndroidReleaseController(IConfiguration configuration) : ControllerBase
    {
        /// <summary>Returns the current public Android release, if one has been published.</summary>
        [HttpGet]
        [ProducesResponseType(typeof(AndroidReleaseInfo), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
        public IActionResult Get()
        {
            var release = configuration.GetSection("AndroidRelease");
            if (!release.Exists())
            {
                return NoContent();
            }

            return ReadRelease(release) is { } info
                ? Ok(info)
                : StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        [HttpGet("Invite")]
        public IActionResult Invite([FromQuery] string? @ref)
        {
            var release = ReadRelease(configuration.GetSection("AndroidRelease"));
            if (release?.InvitationsEnabled != true)
            {
                return NotFound();
            }

            var code = @ref?.Trim();
            if (code is not { Length: 7 } || code.Any(ch => ch is < '0' or > '9'))
            {
                return BadRequest();
            }

            Response.Headers["Cache-Control"] = "no-store";
            Response.Headers["Referrer-Policy"] = "no-referrer";
            Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'";

            var download = HtmlEncoder.Default.Encode(release.DownloadUrl);
            var registration = $"https://app.pastil.pet/ref={code}";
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
                <p>بعد از نصب، از همین صفحه «ادامه در پاستیل» را بزنید تا کد معرف در ثبت‌نام وارد شود.</p>
                <a href="{{download}}" rel="noreferrer">دانلود اپ اندروید</a>
                <a href="{{registration}}">ادامه در پاستیل</a>
                </main></body></html>
                """, "text/html; charset=utf-8");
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

            return new AndroidReleaseInfo(versionCode, versionName, download.AbsoluteUri,
                bool.TryParse(release["InvitationsEnabled"], out var enabled) && enabled);
        }

        public sealed record AndroidReleaseInfo(long VersionCode, string VersionName, string DownloadUrl,
            bool InvitationsEnabled);
    }
}
