namespace InsuranceClaims.Modules.Iam.Authentication;

/// <summary>The approved limits (ADR-030, ADR-059, ADR-082). The database enforces the upper bounds too.</summary>
internal static class AuthenticationPolicy
{
    internal const int MaxConsecutiveFailures = 5;
    internal static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);

    internal static readonly TimeSpan OtpLifetime = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan OtpResendInterval = TimeSpan.FromSeconds(60);

    /// <summary>
    /// At most this many codes go to one phone for one purpose within the window (ADR-260). Staff may go on
    /// after it only with the password and the CAPTCHA; a personal sign-in has neither, so it waits.
    /// </summary>
    internal const int MaxCodesPerWindow = 3;
    internal static readonly TimeSpan OtpWindow = TimeSpan.FromMinutes(10);

    internal static readonly TimeSpan OrganizationSessionLifetime = TimeSpan.FromHours(8);
    internal static readonly TimeSpan OrganizationSessionIdle = TimeSpan.FromMinutes(30);
    internal static readonly TimeSpan PlatformSessionLifetime = TimeSpan.FromHours(4);
    internal static readonly TimeSpan PlatformSessionIdle = TimeSpan.FromMinutes(15);
    internal static readonly TimeSpan PersonalSessionLifetime = TimeSpan.FromHours(2);
    internal static readonly TimeSpan PersonalSessionIdle = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Sign-in and code requests allowed per client address per minute. A transient guard in front
    /// of the durable per-account limits above; it is not one of the approved business limits.
    /// </summary>
    internal const int RequestsPerMinutePerAddress = 10;

    internal const string RateLimitPolicy = "authentication";

    /// <summary>
    /// CAPTCHA questions per client address per minute, counted apart from the requests above. More than
    /// those, since reloading the page or a wrong answer needs another question.
    /// </summary>
    internal const int CaptchasPerMinutePerAddress = 30;

    internal const string CaptchaRateLimitPolicy = "captcha";

    /// <summary>Time to fill in the form around the question (ADR-261).</summary>
    internal static readonly TimeSpan CaptchaLifetime = TimeSpan.FromMinutes(5);

    /// <summary>The rule for a chosen staff password (ADR-254).</summary>
    internal const int MinNewPasswordLength = 12;

    internal static readonly TimeSpan TemporaryPasswordLifetime = TimeSpan.FromHours(24);

    internal const int MaxLoginIdentifierLength = 256;

    /// <summary>Bounds the cost of hashing what an anonymous caller sends.</summary>
    internal const int MaxPasswordLength = 128;
}
