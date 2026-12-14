namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// Every endpoint states who may call it: anonymous access, <see cref="SignedIn"/>, or a tenant
/// permission declared by ORG. An endpoint that states nothing is refused to everyone.
/// </summary>
public static class AccessPolicies
{
    /// <summary>Any valid session, whatever its roles. Only for acting on one's own session.</summary>
    public const string SignedIn = "signed-in";

    /// <summary>A personal OTP session bound to the verified brokerage destination.</summary>
    public const string Personal = "personal-session";
}

/// <summary>How the person of a session proved who they are.</summary>
public static class AuthLevels
{
    /// <summary>SMS code in a personal session.</summary>
    public const string Otp = "Otp";

    /// <summary>CAPTCHA and password only; for members outside the MFA scope of ADR-087.</summary>
    public const string Password = "Password";

    /// <summary>Password and SMS code.</summary>
    public const string Mfa = "Mfa";
}
