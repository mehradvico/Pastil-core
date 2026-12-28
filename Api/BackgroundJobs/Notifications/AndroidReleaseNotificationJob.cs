using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Services.CommonSrv.PushNotificationSrv;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Setting.AppReleases;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Api.BackgroundJobs;

public sealed class AndroidReleaseNotificationJob(AppReleaseService releases, IDataBaseContext db, IFcmSender fcm)
{
    // Code 7 is the first client that reports its installed version when registering for push.
    private const int FirstVersionReportingBuild = 7;

    [DisableConcurrentExecution(90)]
    public async Task RunAsync(CancellationToken ct)
    {
        var release = await releases.LatestAndroidAsync(ct);
        if (release?.VersionCode is not int code || code < FirstVersionReportingBuild ||
            string.IsNullOrWhiteSpace(release.DownloadUrl) || !fcm.IsConfigured) return;

        var eligible = db.PushSubscriptions.AsNoTracking().Where(s => s.IsActive && s.UserId > 0 &&
            s.Platform == "android" && s.Provider == (long)PushProviderEnum.Fcm && s.UserAgent == FcmSender.CustomerApp &&
            s.FcmToken != null && s.FcmToken != "" && (s.AndroidVersionCode == null || s.AndroidVersionCode < code) &&
            (s.LastAndroidReleaseNotified == null || s.LastAndroidReleaseNotified < code));
        var interaction = JsonSerializer.Serialize(new { versionCode = code, versionName = release.VersionName });
        long after = 0;
        while (!ct.IsCancellationRequested)
        {
            var devices = await eligible.Where(s => s.Id > after).OrderBy(s => s.Id).Take(100)
                .Select(s => new { s.Id, s.UserId, s.FcmToken }).ToListAsync(ct);
            if (devices.Count == 0) break;
            foreach (var device in devices)
            {
                ct.ThrowIfCancellationRequested();
                var result = await fcm.SendAsync(device.FcmToken, "نسخه جدید پاستیل در دسترس است!",
                    "برای استفاده از قابلیت های جدید پاستیل اپ را بروزرسانی کنید.", "/", null,
                    $"android-release-{code}", type: "PushAndroidRelease", customerUserId: device.UserId, customerPayload: interaction);
                var subscription = eligible.Where(s => s.Id == device.Id && s.UserId == device.UserId && s.FcmToken == device.FcmToken);
                if (result == PushSendResult.Success)
                    await subscription.ExecuteUpdateAsync(set => set.SetProperty(s => s.LastAndroidReleaseNotified, (int?)code), ct);
                else if (result == PushSendResult.Expired)
                    await subscription.ExecuteUpdateAsync(set => set.SetProperty(s => s.IsActive, false), ct);
            }
            after = devices[^1].Id;
        }
    }
}
