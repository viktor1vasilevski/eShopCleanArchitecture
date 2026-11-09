using eShopMonolith.Application.Helpers;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Tests.Helpers;

public sealed class ImageFormatDetectorTests
{
    [Fact]
    public void Recognises_jpeg_png_and_webp()
    {
        Assert.Equal(ProductImage.Jpeg, ImageFormatDetector.Detect([0xFF, 0xD8, 0xFF, 0xE0]));
        Assert.Equal(ProductImage.Png, ImageFormatDetector.Detect([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]));
        Assert.Equal(ProductImage.WebP, ImageFormatDetector.Detect("RIFF\0\0\0\0WEBP"u8));
    }

    [Fact]
    public void Other_content_is_not_an_image()
    {
        Assert.Null(ImageFormatDetector.Detect("<html><script>"u8));
        Assert.Null(ImageFormatDetector.Detect("GIF89a"u8));
        Assert.Null(ImageFormatDetector.Detect("RIFF\0\0\0\0WAVE"u8));
        Assert.Null(ImageFormatDetector.Detect([]));
    }
}
