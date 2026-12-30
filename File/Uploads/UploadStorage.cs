using Application.Common.Storage;
using System.Collections.Concurrent;

namespace File.Uploads;

// One instance per request. Only new, server-generated keys are eligible for rollback.
public sealed class UploadStorage(IObjectStorageService storage, ILogger<UploadStorage> logger) : IAsyncDisposable
{
    private readonly ConcurrentBag<string> written = new();

    internal static string? ContentTypeFor(string extension) => extension switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".mp4" => "video/mp4",
        ".mov" => "video/quicktime",
        ".webm" => "video/webm",
        ".ogg" => "video/ogg",
        ".pdf" => "application/pdf",
        _ => null
    };

    internal async Task SaveAsync(string key, Stream source, string contentType, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        source.Position = 0;
        if (storage.IsConfigured)
        {
            await storage.UploadAsync(key, source, contentType, ct);
            written.Add(key);
            return;
        }

        var path = Path.Combine("wwwroot", key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        written.Add(key);
        await source.CopyToAsync(destination, ct);
    }

    internal Task SaveWebpAsync(string prefix, List<PictureVariant> variants, CancellationToken ct) =>
        Parallel.ForEachAsync(variants, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = ct },
            async (variant, token) =>
            {
                // A small photo may reuse bytes, but each concurrent write needs its own stream position.
                var bytes = variant.Bytes;
                using var source = new MemoryStream(bytes.Array!, bytes.Offset, bytes.Count, writable: false);
                await SaveAsync($"{prefix}{variant.Suffix}.webp", source, "image/webp", token);
            });

    internal void Commit() => written.Clear();

    public async ValueTask DisposeAsync()
    {
        if (written.IsEmpty) return;
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        foreach (var key in written)
        {
            try
            {
                if (storage.IsConfigured)
                    await storage.DeleteAsync(key, cleanup.Token);
                else
                    System.IO.File.Delete(Path.Combine("wwwroot", key));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not remove incomplete upload {Key}", key);
            }
        }
    }
}
