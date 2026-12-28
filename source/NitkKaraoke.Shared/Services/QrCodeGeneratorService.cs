using QRCoder;

namespace NitkKaraoke.Shared.Services;

/// <summary>
/// Generates offline SVG QR Code Data URIs in pure C# for both Server and Blazor WebAssembly.
/// </summary>
public static class QrCodeGeneratorService
{
    /// <summary>
    /// Generates a base64-encoded SVG data URI for the given content.
    /// </summary>
    public static string GenerateSvgDataUri(string content, int pixelsPerModule = 10, string darkColorHex = "#000000", string lightColorHex = "#ffffff")
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return string.Empty;
        }

        using var qrGenerator = new QRCodeGenerator();
        using var qrCodeData = qrGenerator.CreateQrCode(content, QRCodeGenerator.ECCLevel.Q);
        var qrCode = new SvgQRCode(qrCodeData);
        var svgText = qrCode.GetGraphic(pixelsPerModule, darkColorHex, lightColorHex, drawQuietZones: true);

        var base64Svg = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(svgText));
        return $"data:image/svg+xml;base64,{base64Svg}";
    }
}
