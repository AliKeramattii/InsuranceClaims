namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// Claims of an authenticated principal. Only the backend's authentication handler may issue them,
/// from its own session record; nothing the client sends is copied into them.
/// </summary>
public static class SessionClaimTypes
{
    public const string AccountId = "ic:account_id";

    /// <summary>The organization membership selected for this session. Absent in a personal session.</summary>
    public const string MembershipId = "ic:membership_id";

    /// <summary>The current IAM grant for a separate platform session.</summary>
    public const string PlatformGrantId = "ic:platform_grant_id";

    /// <summary>Identifier of the session record. It is not the secret held by the browser.</summary>
    public const string SessionId = "ic:session_id";

    /// <summary>One of <see cref="AuthLevels"/>, as recorded when the session was created.</summary>
    public const string AuthLevel = "ic:auth_level";
}
