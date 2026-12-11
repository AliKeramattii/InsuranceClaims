using System.Globalization;
using System.Text.RegularExpressions;

namespace InsuranceClaims.Client.Branding;

/// <summary>
/// The brand shown by the interface, taken from the host's configuration. Nothing is made up: what
/// is not configured stays empty and a neutral placeholder is shown. A value that is not safe or not
/// readable is ignored (docs/12-BRANDING_REQUIREMENTS.md).
/// </summary>
public sealed partial record BrandSettings(string? ProductName, string? LogoPath)
{
    private const int MaxNameLength = 100;

    private const double MinimumTextContrast = 4.5;

    public static BrandSettings From(string? productName, string? logoPath)
    {
        string? name = productName?.Trim();
        return new BrandSettings(
            name is { Length: > 0 and <= MaxNameLength } ? name : null,
            logoPath is not null && LocalImage().IsMatch(logoPath) && !logoPath.Contains("..", StringComparison.Ordinal)
                ? logoPath
                : null);
    }

    /// <summary>
    /// CSS variables for the configured colours, or null to keep the default appearance. The primary
    /// colour carries white text, so it is used only if that text stays readable (4.5:1).
    /// </summary>
    public static string? ColorVariables(string? primary, string? accent)
    {
        string css = string.Empty;
        if (primary is not null && HexColor().IsMatch(primary) && ContrastWithWhite(primary) >= MinimumTextContrast)
        {
            css += $"--brand-primary:{primary};";
        }

        if (accent is not null && HexColor().IsMatch(accent))
        {
            css += $"--brand-accent:{accent};";
        }

        return css.Length == 0 ? null : css;
    }

    private static double ContrastWithWhite(string color)
    {
        double Channel(int start)
        {
            double value = int.Parse(color.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        double luminance = (0.2126 * Channel(1)) + (0.7152 * Channel(3)) + (0.0722 * Channel(5));
        return 1.05 / (luminance + 0.05);
    }

    [GeneratedRegex(@"\A#[0-9a-fA-F]{6}\z")]
    private static partial Regex HexColor();

    /// <summary>An image file of this site: no other host, no data or script address.</summary>
    [GeneratedRegex(@"\A/(?!/)[A-Za-z0-9_\-./]{1,200}\.(png|svg|webp|jpg|jpeg)\z", RegexOptions.IgnoreCase)]
    private static partial Regex LocalImage();
}
