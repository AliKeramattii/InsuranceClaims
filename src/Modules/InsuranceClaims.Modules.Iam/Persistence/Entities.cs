namespace InsuranceClaims.Modules.Iam.Persistence;

// Fields follow docs/tasks/TASK-025-DATA_DICTIONARY.md (E01, E04, E05, E06, E08).
// Only what the Phase 06 path needs; further fields arrive with the feature that uses them.

internal sealed class Account
{
    public Guid AccountId { get; set; }
    public required string AccountStatus { get; set; }
    public int SecurityGeneration { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class PhoneCredential
{
    public Guid PhoneCredentialId { get; set; }
    public Guid AccountId { get; set; }

    /// <summary>Encrypted phone number. Never stored or logged in clear text.</summary>
    public required byte[] ProtectedPhone { get; set; }

    /// <summary>Keyed digest of the normalized number, for comparison only.</summary>
    public required byte[] NormalizedPhoneKey { get; set; }

    public required string BindingState { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public Guid? SupersedesPhoneCredentialId { get; set; }
    public DateTimeOffset? ValidFrom { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

internal sealed class StaffCredential
{
    public Guid StaffCredentialId { get; set; }
    public Guid AccountId { get; set; }
    public required string LoginIdentifierKey { get; set; }
    public required string CredentialState { get; set; }

    /// <summary>One-way password hash. Required while the credential is active.</summary>
    public string? PasswordVerifier { get; set; }

    /// <summary>
    /// Set while the password is one an administrator had made. It then never starts a session: until
    /// this moment it can only be replaced, with a code sent to the phone of the account.
    /// </summary>
    public DateTimeOffset? TemporaryPasswordExpiresAt { get; set; }

    public int FactorVersion { get; set; }

    /// <summary>Wrong passwords in a row. Five of them lock the credential until <see cref="LockedUntil"/>.</summary>
    public int FailedSignInCount { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public DateTimeOffset ChangedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class AuthenticationChallenge
{
    public Guid ChallengeId { get; set; }
    public Guid? AccountId { get; set; }
    public Guid? PhoneCredentialId { get; set; }
    public required string PurposeCode { get; set; }
    public required byte[] ContextBinding { get; set; }
    public byte[]? PersonalPhoneKey { get; set; }
    public Guid? PersonalTenantId { get; init; }
    public Guid? StaffTenantId { get; init; }
    public string? FactorEvidenceRef { get; set; }
    public string? CaptchaResultRef { get; set; }
    public int ChallengeGeneration { get; set; }

    /// <summary>Keyed one-way verifier of the OTP. The code itself is never stored.</summary>
    public byte[]? OtpVerifier { get; set; }

    public DateTimeOffset IssuedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? ResendEligibleAt { get; set; }
    public int FailedAttemptCount { get; set; }
    public DateTimeOffset? CooldownUntil { get; set; }
    public required string ChallengeState { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class ReferenceSession
{
    public Guid? PlatformGrantId { get; set; }
    public Guid SessionId { get; set; }

    /// <summary>Digest of the opaque cookie reference. The reference itself is never stored.</summary>
    public required byte[] ReferenceVerifier { get; set; }

    public Guid AccountId { get; set; }
    public required string ContextKind { get; set; }

    // IAM may not depend on ORG, so these two have no foreign key; ORG verifies them per request.
    public Guid? MembershipId { get; set; }
    public Guid? ActingOrganizationId { get; set; }
    public Guid? PersonalTenantId { get; init; }
    public Guid? StaffTenantId { get; init; }

    public int SessionGeneration { get; set; }
    public int AccountGenerationAtIssue { get; set; }
    public required string AuthLevel { get; set; }
    public DateTimeOffset EstablishedAt { get; set; }
    public DateTimeOffset AbsoluteExpiresAt { get; set; }
    public DateTimeOffset LastQualifyingActivityAt { get; set; }
    public DateTimeOffset IdleExpiresAt { get; set; }
    public required string SessionState { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevocationReasonCode { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
