namespace InsuranceClaims.Client.Auth;

/// <summary>
/// Where to go after signing in. The value comes from the address bar, so anything but a path on
/// this site is replaced by the home page; a link cannot send a user elsewhere after sign-in.
/// </summary>
public static class ReturnPath
{
    public const string Home = "/";

    public static string Safe(string? value) =>
        value is { Length: > 0 and <= 2048 }
        && value[0] == '/'
        && !value.StartsWith("//", StringComparison.Ordinal)
        // Browsers read a backslash as a slash, and drop tabs and line breaks from addresses.
        && !value.Contains('\\')
        && !value.Any(char.IsControl)
        && !value.StartsWith("/sign-in", StringComparison.OrdinalIgnoreCase)
            ? value
            : Home;
}
