using System.Globalization;
using InsuranceClaims.Modules.Cfg.Contracts;

namespace InsuranceClaims.Modules.Cfg.Branding;

internal static class BrandColorRules
{
    internal static BrandColors Defaults { get; } = new("#222831", "#F97316");

    internal static bool IsHexColor(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigit);

    internal static bool IsReadable(BrandColors colors) =>
        IsHexColor(colors.PrimaryColor) && IsHexColor(colors.AccentColor)
        && Contrast(colors.PrimaryColor, "#FFFFFF") >= 4.5
        && Contrast(colors.PrimaryColor, colors.AccentColor) >= 3.0;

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
}
