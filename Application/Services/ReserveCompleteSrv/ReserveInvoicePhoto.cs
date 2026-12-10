using ImageMagick;
using System;
using System.Linq;
using System.Text.Json;

namespace Application.Services.ReserveCompleteSrv;

internal static class ReserveInvoicePhoto
{
    private const int MaxSide = 3600;
    private const long MaxPixels = 32_000_000;

    private sealed record Corner(
        [property: System.Text.Json.Serialization.JsonRequired] double X,
        [property: System.Text.Json.Serialization.JsonRequired] double Y);

    public static byte[] Rectify(byte[] source, string mime, string cornersJson)
    {
        if (string.IsNullOrWhiteSpace(cornersJson) || cornersJson.Length > 1024)
            throw InvalidCorners();

        Corner[] corners;
        try { corners = JsonSerializer.Deserialize<Corner[]>(cornersJson, ReserveInvoiceFinancialRules.JsonOptions); }
        catch (JsonException) { throw InvalidCorners(); }
        if (corners?.Length != 4 || corners.Any(p => p == null || !double.IsFinite(p.X) || !double.IsFinite(p.Y) ||
            p.X is < 0 or > 1 || p.Y is < 0 or > 1))
            throw InvalidCorners();
        for (var i = 0; i < 4; i++)
            if (Cross(corners[i], corners[(i + 1) % 4], corners[(i + 2) % 4]) <= 0.00005)
                throw InvalidCorners();
        if (corners[0].X + corners[3].X >= corners[1].X + corners[2].X ||
            corners[0].Y + corners[1].Y >= corners[2].Y + corners[3].Y)
            throw InvalidCorners();

        try
        {
            var settings = new MagickReadSettings
            {
                FrameCount = 1,
                Format = mime switch
                {
                    "image/jpeg" => MagickFormat.Jpeg,
                    "image/png" => MagickFormat.Png,
                    "image/webp" => MagickFormat.WebP,
                    _ => throw new InvoiceDataException("INVOICE_FILE_TYPE_INVALID", "برش فقط برای عکس فاکتور مجاز است.")
                }
            };
            var info = new MagickImageInfo(source, settings);
            if ((long)info.Width * info.Height > MaxPixels)
                throw new InvoiceDataException("INVOICE_IMAGE_TOO_LARGE", "ابعاد عکس فاکتور بیش از حد مجاز است.");

            using var image = new MagickImage(source, settings);
            image.AutoOrient();
            image.ResetPage();
            var points = corners.Select(p => new Corner(p.X * (image.Width - 1), p.Y * (image.Height - 1))).ToArray();
            var width = Math.Max(Distance(points[0], points[1]), Distance(points[3], points[2]));
            var height = Math.Max(Distance(points[0], points[3]), Distance(points[1], points[2]));
            var scale = Math.Min(1d, MaxSide / Math.Max(width, height));
            var outputWidth = (uint)Math.Round(width * scale);
            var outputHeight = (uint)Math.Round(height * scale);
            if (outputWidth < 64 || outputHeight < 64) throw InvalidCorners();

            image.BackgroundColor = MagickColors.White;
            image.VirtualPixelMethod = VirtualPixelMethod.White;
            image.Distort(new DistortSettings(DistortMethod.Perspective)
            {
                Viewport = new MagickGeometry(outputWidth, outputHeight)
            }, points[0].X, points[0].Y, 0, 0,
               points[1].X, points[1].Y, outputWidth - 1, 0,
               points[2].X, points[2].Y, outputWidth - 1, outputHeight - 1,
               points[3].X, points[3].Y, 0, outputHeight - 1);
            image.ResetPage();
            image.Strip();
            return image.ToByteArray(MagickFormat.Png);
        }
        catch (MagickException)
        {
            throw new InvoiceDataException("INVOICE_IMAGE_INVALID", "صاف‌کردن عکس فاکتور ممکن نشد. دوباره عکس بگیرید.");
        }
    }

    private static double Cross(Corner a, Corner b, Corner c) =>
        (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);

    private static double Distance(Corner a, Corner b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static InvoiceDataException InvalidCorners() =>
        new("INVOICE_CORNERS_INVALID", "چهار گوشهٔ کاغذ را به ترتیب بالا چپ، بالا راست، پایین راست و پایین چپ مشخص کنید.");
}
