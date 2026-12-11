using System.Resources;
using System.Runtime.CompilerServices;

namespace InsuranceClaims.Client.Resources;

/// <summary>
/// Every text the user reads, from UiText.resx. The neutral resource is Persian, the product's only
/// language, so nothing depends on the browser's culture.
/// </summary>
public static class UiText
{
    private static readonly ResourceManager Texts = new(typeof(UiText).FullName!, typeof(UiText).Assembly);

    public static string AccessDenied => Get();

    public static string BackHome => Get();

    public static string BrandPlaceholder => Get();

    public static string Captcha => Get();

    public static string ChooseMembership => Get();

    public static string ErrorReference => Get();

    public static string Loading => Get();

    public static string LoginIdentifier => Get();

    public static string NavCases => Get();

    public static string NavHome => Get();

    public static string NavReports => Get();

    public static string NavSettings => Get();

    public static string NavigationLabel => Get();

    public static string NotBuiltYet => Get();

    public static string NotFoundTitle => Get();

    public static string Organization => Get();

    public static string OtpCode => Get();

    public static string OtpFormat => Get();

    public static string OtpHelp => Get();

    public static string OtpSubmit => Get();

    public static string OtpTitle => Get();

    public static string Password => Get();

    public static string RequiredFields => Get();

    public static string RuntimeCheckButton => Get();

    public static string RuntimeCheckFailed => Get();

    public static string RuntimeCheckPassed => Get();

    public static string RuntimeCheckReady => Get();

    public static string RuntimeCheckTitle => Get();

    public static string SignInSubmit => Get();

    public static string SignInTitle => Get();

    public static string SignOut => Get();

    public static string SkipToContent => Get();

    public static string StartOver => Get();

    public static string Working => Get();

    /// <summary>
    /// The message for a problem code of the API. A code without a text of its own gets the general
    /// message: nothing the server sent is ever shown as it is.
    /// </summary>
    public static string ForProblem(string code) =>
        Texts.GetString("Error_" + code) ?? Texts.GetString("Error_unknown")!;

    private static string Get([CallerMemberName] string name = "") =>
        Texts.GetString(name) ?? throw new MissingManifestResourceException($"No text named '{name}'.");
}
