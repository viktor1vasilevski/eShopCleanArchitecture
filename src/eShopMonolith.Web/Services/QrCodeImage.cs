using QRCoder;

namespace eShopMonolith.Web.Services;

/// <summary>
/// A QR code as a <c>data:</c> PNG for an <c>&lt;img&gt;</c>: drawn on the server, so the page needs no script and the
/// strict CSP stays as it is (<c>img-src</c> allows <c>data:</c>). The PNG is written by QRCoder itself, without
/// System.Drawing.
/// </summary>
public static class QrCodeImage
{
    public static string ToDataUri(string text)
    {
        using var generator = new QRCodeGenerator();
        // Q: a quarter of the code may be unreadable (a reflection on the screen) and the phone still reads it.
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        var png = new PngByteQRCode(data).GetGraphic(pixelsPerModule: 6);
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }
}
