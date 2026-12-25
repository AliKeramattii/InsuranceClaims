using System.Globalization;
using System.Text.RegularExpressions;

namespace InsuranceClaims.Client.Branding;

/// <summary>
/// A brand as the interface shows it: the platform's own, or one brokerage's. Nothing is made up:
/// what is not configured stays empty and the default appearance is used. A value that is not safe or
/// not readable is ignored (docs/12-BRANDING_REQUIREMENTS.md).
/// </summary>
/// <param name="Key">The brokerage's name in its address (/b/{key}/sign-in); null for the platform.</param>
/// <param name="Colors">CSS variables for the accepted colours, or null for the default appearance.</param>
public sealed partial record BrandSettings(
    string? ProductName, string? LogoPath, string? Colors = null, string? Key = null)
{
    private const int MaxNameLength = 100;

    private const double MinimumTextContrast = 4.5;

    private const double MinimumMarkContrast = 3.0;

    private const string DefaultPrimary = "#16325C";

    private const string DefaultAccent = "#14B8A6";

    public static BrandSettings From(
        string? productName,
        string? logoPath,
        string? primaryColor = null,
        string? accentColor = null,
        string? key = null)
    {
        string? name = productName?.Trim();
        return new BrandSettings(
            name is { Length: > 0 and <= MaxNameLength } ? name : null,
            logoPath is not null && LocalImage().IsMatch(logoPath) && !logoPath.Contains("..", StringComparison.Ordinal)
                ? logoPath
                : null,
            ColorVariables(primaryColor, accentColor),
            IsKey(key) ? key : null);
    }

    public bool DedicatedTenant { get; init; }

    public string SignInPath => !DedicatedTenant && Key is { } key ? $"b/{key}/sign-in" : "sign-in";

    /// <summary>Lower-case letters, digits and hyphens: safe as a part of an address.</summary>
    public static bool IsKey(string? value) => value is not null && BrandKey().IsMatch(value);

    /// <summary>
    /// CSS variables for the configured colours, or null to keep the default appearance. The primary
    /// colour carries white text, so it is used only if that text stays readable (4.5:1). The accent
    /// marks things on the primary colour, so it must stand out from it (3:1); where neither the
    /// configured nor the default accent does, white is used.
    /// </summary>
    public static string? ColorVariables(string? primary, string? accent)
    {
        bool ownPrimary = primary is not null && HexColor().IsMatch(primary)
            && Contrast(primary, "#FFFFFF") >= MinimumTextContrast;
        string background = ownPrimary ? primary! : DefaultPrimary;
        bool ownAccent = accent is not null && HexColor().IsMatch(accent)
            && Contrast(accent, background) >= MinimumMarkContrast;

        string css = ownPrimary ? $"--brand-primary:{primary};" : string.Empty;
        if (ownAccent)
        {
            css += $"--brand-accent:{accent};";
        }
        else if (Contrast(DefaultAccent, background) < MinimumMarkContrast)
        {
            css += "--brand-accent:#FFFFFF;";
        }

        return css.Length == 0 ? null : css;
    }

    private static double Contrast(string first, string second)
    {
        double one = Luminance(first);
        double other = Luminance(second);
        return (Math.Max(one, other) + 0.05) / (Math.Min(one, other) + 0.05);
    }

    private static double Luminance(string color)
    {
        double Channel(int start)
        {
            double value = int.Parse(color.AsSpan(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(1)) + (0.7152 * Channel(3)) + (0.0722 * Channel(5));
    }

    [GeneratedRegex(@"\A#[0-9a-fA-F]{6}\z")]
    private static partial Regex HexColor();

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]{0,49}\z")]
    private static partial Regex BrandKey();

    /// <summary>An image file of this site: no other host, no data or script address.</summary>
    [GeneratedRegex(@"\A/(?!/)[A-Za-z0-9_\-./]{1,200}\.(png|svg|webp|jpg|jpeg)\z", RegexOptions.IgnoreCase)]
    private static partial Regex LocalImage();
}
