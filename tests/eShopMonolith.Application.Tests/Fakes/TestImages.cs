namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>Bytes that start like a PNG: the application checks the header only, it does not decode the picture.</summary>
internal static class TestImages
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static byte[] Png(int size = 64)
    {
        var bytes = new byte[size];
        PngSignature.CopyTo(bytes, 0);
        return bytes;
    }
}
