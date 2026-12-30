using ImageMagick;
using ImageMagick.Formats;

namespace File.Uploads;

internal sealed record PictureVariant(string Suffix, ArraySegment<byte> Bytes);

public sealed class PictureProcessor
{
    private const int MaxDimension = 8000;
    private const int MaxFrames = 256;
    private const long MaxPixels = 25_000_000;
    private const long MaxAnimationPixels = 100_000_000;
    private static readonly (string Suffix, uint Width)[] Sizes = [("-lg", 900), ("-md", 500), ("-sm", 300)];

    // Shared by both upload routes and the admin rebuild. Never hold a slot during a storage request.
    private readonly SemaphoreSlim slots = new(2, 2);

    internal static void ConfigureResourceLimits()
    {
        // Native limits also apply during Ping, before managed code can inspect the frame list.
        ResourceLimits.ListLength = Math.Min(ResourceLimits.ListLength, (ulong)MaxFrames);
        ResourceLimits.Width = Math.Min(ResourceLimits.Width, (ulong)MaxDimension);
        ResourceLimits.Height = Math.Min(ResourceLimits.Height, (ulong)MaxDimension);
        ResourceLimits.Thread = Math.Min(ResourceLimits.Thread, 2UL);
        ResourceLimits.Memory = Math.Min(ResourceLimits.Memory, 256UL * 1024 * 1024);
        ResourceLimits.Disk = Math.Min(ResourceLimits.Disk, 1024UL * 1024 * 1024);
        ResourceLimits.MaxProfileSize = Math.Min(ResourceLimits.MaxProfileSize, 8UL * 1024 * 1024);
    }

    internal static MagickFormat FormatFor(string? extension) => extension?.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => MagickFormat.Jpeg,
        ".png" => MagickFormat.Png,
        ".webp" => MagickFormat.WebP,
        ".gif" => MagickFormat.Gif,
        _ => MagickFormat.Unknown
    };

    internal async Task<bool> ValidateGifAsync(Stream source, CancellationToken ct)
    {
        await slots.WaitAsync(ct);
        try
        {
            using var frames = new MagickImageCollection();
            // Validate the image data too. Never coalesce, resize or re-encode the original GIF.
            return Read(source, MagickFormat.Gif, frames, ct);
        }
        catch (MagickException)
        {
            return false;
        }
        finally
        {
            slots.Release();
        }
    }

    internal async Task<List<PictureVariant>?> EncodeAsync(Stream source, MagickFormat input,
        bool rebuild, CancellationToken ct)
    {
        if (input is MagickFormat.Unknown or MagickFormat.Gif)
            return null;

        await slots.WaitAsync(ct);
        try
        {
            using var images = new MagickImageCollection();
            if (!Read(source, input, images, ct))
                return null;
            if (images.Count > 1)
                images.Coalesce();

            var format = rebuild ? input : MagickFormat.WebP;
            var variants = new List<PictureVariant>(4);
            var width = images[0].Width;
            var height = images[0].Height;
            var encoded = default(ArraySegment<byte>);
            if (!rebuild)
            {
                encoded = Encode(images, format, ct);
                variants.Add(new("", encoded));
            }

            // Shrink from largest to smallest, never upsample or encode identical dimensions twice.
            foreach (var (suffix, target) in Sizes)
            {
                ct.ThrowIfCancellationRequested();
                if (images[0].Width > target)
                {
                    var targetHeight = (uint)Math.Max(1L, (long)target * height / width);
                    foreach (var frame in images)
                    {
                        ct.ThrowIfCancellationRequested();
                        frame.Resize(new MagickGeometry(target, targetHeight) { IgnoreAspectRatio = true });
                        frame.ResetPage();
                    }
                    encoded = default;
                }
                if (encoded.Array == null)
                    encoded = Encode(images, format, ct);
                variants.Add(new(suffix, encoded));
            }
            return variants;
        }
        catch (MagickException)
        {
            return null;
        }
        finally
        {
            slots.Release();
        }
    }

    private static bool Read(Stream source, MagickFormat format, MagickImageCollection images, CancellationToken ct)
    {
        var settings = new MagickReadSettings { Format = format };
        images.Ping(source, settings);
        if (!WithinLimits(images)) return false;

        ct.ThrowIfCancellationRequested();
        source.Position = 0;
        images.Read(source, settings);
        ct.ThrowIfCancellationRequested();
        return WithinLimits(images);
    }

    private static bool WithinLimits(MagickImageCollection images)
    {
        if (images.Count is 0 or > MaxFrames) return false;
        uint width = 0, height = 0;
        foreach (var frame in images)
        {
            width = Math.Max(width, Math.Max(frame.Width, frame.Page.Width));
            height = Math.Max(height, Math.Max(frame.Height, frame.Page.Height));
        }
        if (width > MaxDimension || height > MaxDimension) return false;
        var pixels = (long)width * height;
        return pixels is > 0 and <= MaxPixels && pixels * images.Count <= MaxAnimationPixels;
    }

    private static ArraySegment<byte> Encode(MagickImageCollection images, MagickFormat format, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var output = new MemoryStream();
        foreach (var frame in images)
            frame.Quality = 85;

        if (format == MagickFormat.WebP)
            images.Write(output, new WebPWriteDefines { Method = 2, Lossless = images.Any(frame => frame.HasAlpha) });
        else
            images.Write(output, format);

        return new ArraySegment<byte>(output.GetBuffer(), 0, checked((int)output.Length));
    }
}
