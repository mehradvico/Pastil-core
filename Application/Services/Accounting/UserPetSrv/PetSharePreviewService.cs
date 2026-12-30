#nullable enable
using Application.Common.Interface;
using ImageMagick;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Accounting.UserPetSrv;

/// <summary>Public link previews are scoped to one already-shared cover image, never to a pet ID alone.</summary>
public sealed class PetSharePreviewService(IDataBaseContext db, HttpClient files)
{
    public async Task<string?> FindCoverAsync(long petId, Guid photo, CancellationToken ct)
    {
        if (petId <= 0 || photo == Guid.Empty) return null;
        var compact = photo.ToString("N");
        var dashed = photo.ToString("D");
        var cover = await db.Pictures.AsNoTracking()
            .Where(p => (p.GuidName == compact || p.GuidName == dashed)
                && db.UserPets.Any(pet => pet.Id == petId && pet.Active && !pet.Deleted &&
                    (pet.PictureId == p.Id || (pet.PictureId == null &&
                        pet.UserPetPictures.Any(item => !item.Deleted && item.PictureId == p.Id)))))
            .Select(p => new { p.Url, p.GuidName, p.Extension })
            .FirstOrDefaultAsync(ct);

        if (cover == null) return null;
        var directory = cover.Url?.Trim('/');
        var extension = cover.Extension?.ToLowerInvariant();
        if (directory == null || !Regex.IsMatch(directory, @"\A(?:Media|StaticFile)/[0-9]{4}/[0-9]{1,2}/[0-9]{1,2}\z", RegexOptions.IgnoreCase)
            || (!string.Equals(cover.GuidName, compact, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(cover.GuidName, dashed, StringComparison.OrdinalIgnoreCase))
            || extension is not (".jpg" or ".jpeg" or ".png" or ".webp")) return null;
        return $"{directory}/{cover.GuidName}{extension}";
    }

    // Some link unfurlers cannot display WebP. Use the existing resized asset and strip metadata.
    public async Task<byte[]?> ReadJpegAsync(long petId, Guid photo, CancellationToken ct)
    {
        var path = await FindCoverAsync(petId, photo, ct);
        if (path == null) return null;
        try
        {
            var bytes = await ReadCoverAsync(path, ct);
            if (bytes == null) return null;
            var settings = new MagickReadSettings
            {
                FrameCount = 1,
                Format = System.IO.Path.GetExtension(path) switch
                {
                    ".webp" => MagickFormat.WebP,
                    ".png" => MagickFormat.Png,
                    _ => MagickFormat.Jpeg
                }
            };
            var info = new MagickImageInfo(bytes, settings);
            if (info.Width > 4096 || info.Height > 4096 || (long)info.Width * info.Height > 8_000_000) return null;
            using var image = new MagickImage(bytes, settings);
            image.AutoOrient();
            if (image.Width > 900 || image.Height > 900) image.Resize(900, 900);
            image.Strip();
            image.Quality = 88;
            return image.ToByteArray(MagickFormat.Jpeg);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (HttpRequestException) { return null; }
        catch (MagickException) { return null; }
    }

    private async Task<byte[]?> ReadCoverAsync(string path, CancellationToken ct)
    {
        // Legacy uploads do not always have every thumbnail size.
        foreach (var suffix in new[] { "-lg", "-md", "" })
        {
            using var response = await files.GetAsync(path.Insert(path.LastIndexOf('.'), suffix), ct);
            if (response.IsSuccessStatusCode) return await response.Content.ReadAsByteArrayAsync(ct);
            if (response.StatusCode != System.Net.HttpStatusCode.NotFound) break;
        }
        return null;
    }
}
