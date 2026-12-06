using System.IO;
using Avalonia.Media.Imaging;
using QRCoder;

namespace MiniMartPOS.Desktop.Printing;

public static class QrBitmapHelper
{
    public static Bitmap? GenerateQrBitmap(string payload, int pixelsPerModule = 7)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var pngQr = new PngByteQRCode(data);
        var bytes = pngQr.GetGraphic(pixelsPerModule);
        using var ms = new MemoryStream(bytes);
        return new Bitmap(ms);
    }
}
