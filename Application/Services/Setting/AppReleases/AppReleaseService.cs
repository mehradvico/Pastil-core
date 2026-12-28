#nullable enable
using System;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Application.Common.Interface;
using Entities.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Application.Services.Setting.AppReleases;

public sealed class ReleaseInput
{
    [Required, RegularExpression("^(android|ios|web|provider-android|provider-windows)$")] public string Platform { get; set; } = "";
    [Required, StringLength(48)] public string VersionName { get; set; } = "";
    [Range(1, int.MaxValue)] public int? VersionCode { get; set; }
    [StringLength(2048)] public string? DownloadUrl { get; set; }
    [StringLength(12000)] public string? Features { get; set; }
    [StringLength(12000)] public string? Improvements { get; set; }
    [StringLength(12000)] public string? Fixes { get; set; }
    public bool Publish { get; set; }
    public int Revision { get; set; }
}

public sealed record ReleasePage(AppRelease[] List, int TotalCount);
public sealed record ReleaseWriteResult(AppRelease? Release = null, string? Error = null, bool Conflict = false);

public sealed class AppReleaseService(IDataBaseContext db)
{
    public const string AndroidDownloadUrl = "https://file.pastil.pet/downloads/pastil-android.apk";
    public async Task<ReleasePage> ListAsync(string? platform, int page, int size, CancellationToken ct)
    {
        var rows = db.AppReleases.AsNoTracking();
        if (!string.IsNullOrEmpty(platform)) rows = rows.Where(x => x.Platform == platform);
        var count = await rows.CountAsync(ct);
        var list = await rows.OrderByDescending(x => x.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        return new(list, count);
    }

    public Task<AppRelease?> LatestAndroidAsync(CancellationToken ct) => db.AppReleases.AsNoTracking()
        .Where(x => x.Platform == "android" && x.PublishedAt != null)
        .OrderByDescending(x => x.VersionCode).FirstOrDefaultAsync(ct);

    public async Task<ReleaseWriteResult> SaveAsync(long? id, ReleaseInput input, CancellationToken ct)
    {
        if (input.Platform == "android" && input.VersionCode == null)
            return new(Error: "کد بیلد اندروید را وارد کنید.");
        var url = input.DownloadUrl?.Trim();
        if (!string.IsNullOrEmpty(url) && (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host) || uri.UserInfo.Length != 0))
            return new(Error: "یک لینک دانلود معتبر با HTTPS وارد کنید.");
        if (input.Platform == "android" && input.Publish) url = AndroidDownloadUrl;

        var row = id.HasValue ? await db.AppReleases.AsTracking().SingleOrDefaultAsync(x => x.Id == id.Value, ct) : new AppRelease();
        if (row == null) return new();
        if (id.HasValue && row.Revision != input.Revision) return Changed();
        if (row.PublishedAt.HasValue && (!input.Publish || row.Platform != input.Platform
            || row.VersionName != input.VersionName.Trim() || row.VersionCode != input.VersionCode))
            return new(Error: "برای بیلد یا شمارهٔ نسخهٔ جدید، یک نسخه اضافه کنید.");

        row.Platform = input.Platform;
        row.VersionName = input.VersionName.Trim();
        row.VersionCode = input.VersionCode;
        row.DownloadUrl = string.IsNullOrEmpty(url) ? null : url;
        row.Features = input.Features?.Trim();
        row.Improvements = input.Improvements?.Trim();
        row.Fixes = input.Fixes?.Trim();
        if (input.Publish) row.PublishedAt ??= DateTime.UtcNow;
        row.Revision++;
        if (!id.HasValue) db.AppReleases.Add(row);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return new(Error: "این نسخه یا کد بیلد قبلاً برای همین اپلیکیشن ثبت شده است.", Conflict: true);
        }
        return new(row);
    }

    public async Task<ReleaseWriteResult> DeleteDraftAsync(long id, int revision, CancellationToken ct)
    {
        var row = await db.AppReleases.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (row == null) return new();
        if (row.Revision != revision) return Changed();
        if (row.PublishedAt.HasValue) return new(Error: "فقط پیش‌نویس قابل حذف است.");
        db.AppReleases.Remove(row);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        return new(row);
    }

    private static ReleaseWriteResult Changed() => new(Error: "این نسخه تغییر کرده است. فهرست را تازه کنید.", Conflict: true);
}
