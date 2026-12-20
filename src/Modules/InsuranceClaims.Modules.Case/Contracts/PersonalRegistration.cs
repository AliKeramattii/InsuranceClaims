using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;

namespace InsuranceClaims.Modules.Case.Contracts;

/// <summary>
/// Resolve independently reviewed direct registration authority for the current account and destination.
/// Must verify current identity, permission, direct side and role, verified contact, and a unique
/// unused decision by an authorized human reviewer. OTP alone cannot establish any of these facts.
/// No representation or automatic permission to read the resulting case.
/// </summary>
public interface IPersonalRegistrationEvidence
{
    Task<RegistrationAuthority?> VerifyAsync(PersonalSessionScope session, string side, string role,
        DbTransaction transaction, CancellationToken token);
}

public sealed record RegistrationAuthority(Guid EvidenceId, Guid ReviewerAccountId, string VerifiedMobile,
    DateTimeOffset ExpiresAt);
