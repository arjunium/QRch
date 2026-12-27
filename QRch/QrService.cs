using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using QRCoder;

namespace QRch;

/// <summary>
/// Offline URL normalization and QR PNG generation. Never performs any network access.
/// </summary>
internal static partial class QrService
{
    // Maximum payload size for QR version 40, error correction level M, byte mode.
    public const int MaxPayloadBytes = 2331;

    private static readonly byte[] DarkColor = [0x0F, 0x17, 0x2A, 0xFF];
    private static readonly byte[] LightColor = [0xFF, 0xFF, 0xFF, 0xFF];

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9+.-]*://", RegexOptions.CultureInvariant)]
    private static partial Regex SchemePattern();

    public enum InputStatus
    {
        Empty,
        Invalid,
        TooLong,
        Valid
    }

    public static string NormalizeUrl(string raw)
    {
        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        return SchemePattern().IsMatch(trimmed) ? trimmed : "https://" + trimmed;
    }

    public static InputStatus Validate(string raw, out string normalized, out string message)
    {
        normalized = NormalizeUrl(raw);
        message = string.Empty;

        if (normalized.Length == 0)
        {
            message = "Type or paste a link above — your QR code will appear as you type.";
            return InputStatus.Empty;
        }

        if (normalized.Any(char.IsWhiteSpace) || normalized.Any(char.IsControl))
        {
            message = "Links can't contain spaces or line breaks. Please check the address.";
            return InputStatus.Invalid;
        }

        if (normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
            {
                message = "Add a website address after https:// — for example, example.com";
                return InputStatus.Invalid;
            }
        }

        var byteCount = Encoding.UTF8.GetByteCount(normalized);
        if (byteCount > MaxPayloadBytes)
        {
            message = $"That link is too long for one QR code ({byteCount:N0} / {MaxPayloadBytes:N0} bytes). Try a shorter link.";
            return InputStatus.TooLong;
        }

        message = $"Ready to share • {normalized}";
        return InputStatus.Valid;
    }

    public static byte[] GeneratePng(string payload, int pixelsPerModule = 12)
    {
        var generator = new QRCodeGenerator();
        var data = generator.CreateQrCode(
            payload,
            QRCodeGenerator.ECCLevel.M,
            forceUtf8: true,
            utf8BOM: false,
            QRCodeGenerator.EciMode.Utf8,
            requestedVersion: -1);

        var pngCode = new PngByteQRCode(data);
        return pngCode.GetGraphic(pixelsPerModule, DarkColor, LightColor, drawQuietZones: true);
    }

    public static string SuggestFileName(string normalized)
    {
        var stem = "qr-code";
        if (Uri.TryCreate(normalized, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host))
        {
            var candidate = uri.Host.Replace("www.", "", StringComparison.OrdinalIgnoreCase)
                .Replace('.', '-');
            var invalid = Path.GetInvalidFileNameChars();
            candidate = new string(candidate.Select(c => invalid.Contains(c) ? '-' : c).ToArray());
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                stem = candidate;
            }
        }

        return stem + ".png";
    }
}
