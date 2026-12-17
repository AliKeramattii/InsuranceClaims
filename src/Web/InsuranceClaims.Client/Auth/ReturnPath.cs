using System.Text.RegularExpressions;

namespace InsuranceClaims.Client.Auth;

/// <summary>
/// Where to go after signing in. The value comes from the address bar, so anything but a path on
/// this site is replaced by the home page; a link cannot send a user elsewhere after sign-in.
/// </summary>
public static partial class ReturnPath
{
    public const string Home = "/";

    public static string Safe(string? value) =>
        value is { Length: > 0 and <= 2048 }
        && value[0] == '/'
        && !value.StartsWith("//", StringComparison.Ordinal)
        // Browsers read a backslash as a slash, and drop tabs and line breaks from addresses.
        && !value.Contains('\\')
        && !value.Any(char.IsControl)
        && !value.Split(['?', '#'], 2)[0].Split('/').Any(IsUnsafeSegment)
        && !SignInAddress().IsMatch(value)
            ? value
            : Home;

    // Treat the return address as relative to the installation, including at the root.
    public static string ForNavigation(string? value) => "./" + Safe(value)[1..];

    private static bool IsUnsafeSegment(string segment) =>
        segment.Contains("%2f", StringComparison.OrdinalIgnoreCase)
        || segment.Contains("%5c", StringComparison.OrdinalIgnoreCase)
        || segment.Replace("%2e", ".", StringComparison.OrdinalIgnoreCase) is "." or "..";

    /// <summary>The sign-in page, the platform's or a brokerage's: returning there would go nowhere.</summary>
    [GeneratedRegex(@"\A/(b/[^/?#]+/)?sign-in", RegexOptions.IgnoreCase)]
    private static partial Regex SignInAddress();
}
