using Application.Services.ProductSrvs.ProductImageEnhanceSrv;
using ImageMagick;
using Xunit;

namespace Application.Tests.PastilAI;

public class ProductImageEnhanceFramingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Off_center_subject_is_cropped_centered_and_padded_on_a_square_white_canvas(bool transparent)
    {
        using var source = new MagickImage(transparent ? MagickColors.Transparent : MagickColors.White, 400, 300);
        using var subject = new MagickImage(MagickColors.Red, 100, 60);
        source.Composite(subject, 20, 10, CompositeOperator.Over);

        var output = ProductImageEnhanceService.FrameOnWhiteCanvas(source.ToByteArray(MagickFormat.Png), outputSize: 1024, paddingPercent: 7);

        Assert.NotNull(output);
        using var framed = new MagickImage(output, MagickFormat.Png);
        Assert.Equal(1024u, framed.Width);
        Assert.Equal(1024u, framed.Height);
        using var pixels = framed.GetPixels();
        var rgba = pixels.ToByteArray("RGBA")!;

        byte[] PixelAt(int x, int y)
        {
            var offset = (y * 1024 + x) * 4;
            return rgba[offset..(offset + 4)];
        }

        Assert.Equal(new byte[] { 255, 255, 255, 255 }, PixelAt(2, 2));
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, PixelAt(1021, 1021));
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, PixelAt(512, 512));

        var left = 0;
        while (left < 1024 && PixelAt(left, 512)[1] >= 245) left++;
        var right = 1023;
        while (right > left && PixelAt(right, 512)[1] >= 245) right--;
        Assert.InRange(right - left + 1, 1, 884);
        Assert.InRange(left, 60, 500);
    }

    [Fact]
    public void A_blank_white_image_is_reported_as_having_no_subject()
    {
        using var source = new MagickImage(MagickColors.White, 300, 300);

        Assert.Null(ProductImageEnhanceService.FrameOnWhiteCanvas(source.ToByteArray(MagickFormat.Png), outputSize: 1024, paddingPercent: 7));
    }

    [Fact]
    public void A_white_product_on_transparency_is_detected_by_its_alpha()
    {
        using var source = new MagickImage(MagickColors.Transparent, 300, 300);
        using var subject = new MagickImage(MagickColors.White, 100, 60);
        source.Composite(subject, 20, 10, CompositeOperator.Over);

        Assert.NotNull(ProductImageEnhanceService.FrameOnWhiteCanvas(
            source.ToByteArray(MagickFormat.Png), outputSize: 1024, paddingPercent: 7));
    }

    [Fact]
    public void An_opaque_photo_with_background_at_its_edges_is_rejected()
    {
        using var source = new MagickImage(MagickColors.Gray, 300, 300);

        Assert.Null(ProductImageEnhanceService.FrameOnWhiteCanvas(
            source.ToByteArray(MagickFormat.Png), outputSize: 1024, paddingPercent: 7));
    }
}
