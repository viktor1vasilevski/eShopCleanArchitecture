using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Helpers;

/// <summary>
/// Recognises an image by its first bytes ("magic numbers"). The file name and the content type sent by
/// the browser are chosen by the client and can be anything, so they are never trusted.
/// </summary>
public static class ImageFormatDetector
{
    /// <summary>How many bytes from the start of the file <see cref="Detect"/> needs.</summary>
    public const int HeaderLength = 12;

    private static ReadOnlySpan<byte> JpegSignature => [0xFF, 0xD8, 0xFF];
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static ReadOnlySpan<byte> Riff => "RIFF"u8;
    private static ReadOnlySpan<byte> WebP => "WEBP"u8;

    /// <summary>Returns the content type of a supported image, or <c>null</c> if the bytes are not one.</summary>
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
