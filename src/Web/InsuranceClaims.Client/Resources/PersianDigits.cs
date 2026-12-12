using System.Globalization;

namespace InsuranceClaims.Client.Resources;

/// <summary>
/// Persian digits for numbers a person reads. Identifiers, codes the user types and addresses stay
/// as they are (docs/31-UI_DESIGN_SYSTEM.md).
/// </summary>
public static class PersianDigits
{
    public static string Of(int number) => Of(number.ToString(CultureInfo.InvariantCulture));

    public static string Of(string text) =>
        string.Create(text.Length, text, static (target, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                target[i] = char.IsAsciiDigit(source[i]) ? (char)('۰' + (source[i] - '0')) : source[i];
            }
        });
}
