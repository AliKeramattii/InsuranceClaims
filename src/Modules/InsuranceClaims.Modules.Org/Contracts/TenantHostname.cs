using System.Globalization;
using System.Net;

namespace InsuranceClaims.Modules.Org.Contracts;

public static class TenantHostname
{
    /// <summary>Returns the canonical DNS name, without a port or root dot.</summary>
    public static string? Normalize(string value)
    {
        string ascii;
        try
        {
            ascii = new IdnMapping { UseStd3AsciiRules = true }.GetAscii(value).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return null;
        }

        if (ascii.EndsWith('.'))
        {
            ascii = ascii[..^1];
        }

        if (ascii.Length is < 1 or > 253 || IPAddress.TryParse(ascii, out _))
        {
            return null;
        }

        foreach (string label in ascii.Split('.'))
        {
            if (label.Length is < 1 or > 63 || label[0] == '-' || label[^1] == '-'
                || label.Any(c => c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-')))
            {
                return null;
            }
        }

        return ascii;
    }
}
