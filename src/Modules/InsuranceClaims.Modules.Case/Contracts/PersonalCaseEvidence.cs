using System.Data.Common;

namespace InsuranceClaims.Modules.Case.Contracts;

/// <summary>
/// Resolves the approved independent identity and party-attribution evidence for this exact review.
/// The verifier checks the reviewing brokerage actor, the active verified personal account, the
/// direct party attribution, and the approved policy for limited case tracking. OTP or a shared
/// contact number alone cannot satisfy this contract. An unconfigured verifier denies approval.
/// </summary>
public interface IPersonalCaseEvidence
{
    Task<VerifiedPersonalCaseEvidence?> ResolveAsync(PersonalCaseReview review, DbTransaction transaction,
        CancellationToken cancellationToken);
}

/// <summary>CaseVersion is the Base64Url case row version without HTTP ETag quotes.</summary>
public sealed record PersonalCaseReview(Guid TenantId, Guid CaseId, Guid PartyId, string CaseVersion,
    Guid ReviewerAccountId, Guid ReviewerMembershipId, Guid EvidenceId);

/// <summary>Opaque references from approved evidence. Identity documents and raw PII stay with their owner.</summary>
public sealed record VerifiedPersonalCaseEvidence(Guid AccountId, Guid DecisionReference, DateTimeOffset? ExpiresAt);
