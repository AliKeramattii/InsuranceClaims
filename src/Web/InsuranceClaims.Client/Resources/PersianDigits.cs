using System.Globalization;

namespace InsuranceClaims.Client.Resources;

/// <summary>
/// Persian digits for numbers a person reads. Identifiers, codes the user types and addresses stay
/// as they are (docs/31-UI_DESIGN_SYSTEM.md).
/// </summary>
public static class PersianDigits
{
    public static string Of(int number) => Of(number.ToString(CultureInfo.InvariantCulture));

    /// <summary>A quantity, with the Persian thousands separator. Versions, pages and codes use <see cref="Of(int)"/>.</summary>
    public static string Count(long number) => Of(number.ToString("#,##0", CultureInfo.InvariantCulture).Replace(',', '٬'));

    /// <summary>Normalizes Persian and Arabic-Indic digits in fields whose API requires ASCII.</summary>
    public static string ToAscii(string text) => string.Create(text.Length, text, static (target, source) =>
    {
        for (int i = 0; i < source.Length; i++)
        {
            char digit = source[i];
            target[i] = digit switch
            {
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (digit - '\u06F0')),
                >= '\u0660' and <= '\u0669' => (char)('0' + (digit - '\u0660')),
                _ => digit,
            };
        }
    });

    public static string Of(string text) =>
        string.Create(text.Length, text, static (target, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                target[i] = char.IsAsciiDigit(source[i]) ? (char)('۰' + (source[i] - '0')) : source[i];
            }
        });
}
