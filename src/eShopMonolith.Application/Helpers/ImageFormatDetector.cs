using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Helpers;

/// <summary>
/// Recognises an image by its first bytes. The file name and content type come from the client, so they are never
/// trusted.
/// </summary>
public static class ImageFormatDetector
{
    public const int HeaderLength = 12;

    private static ReadOnlySpan<byte> JpegSignature => [0xFF, 0xD8, 0xFF];
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static ReadOnlySpan<byte> Riff => "RIFF"u8;
    private static ReadOnlySpan<byte> WebP => "WEBP"u8;

    public static string? Detect(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith(JpegSignature))
            return ProductImage.Jpeg;
        if (header.StartsWith(PngSignature))
            return ProductImage.Png;
        // WebP: "RIFF" + 4-byte file size + "WEBP".
        if (header.Length >= HeaderLength && header.StartsWith(Riff) && header.Slice(8, 4).SequenceEqual(WebP))
            return ProductImage.WebP;

        return null;
    }
}
