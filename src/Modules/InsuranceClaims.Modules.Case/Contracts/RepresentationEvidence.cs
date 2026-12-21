using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Case.Contracts;

public sealed record RepresentationScope(Guid TenantId, Guid RequestId, Guid ApplicantId, Guid EvidenceId,
    Guid EvidenceVersionId, Guid CaseId, Guid PartyId, string CaseVersion, Guid DecisionId);
public sealed record RepresentationDecision(bool Approved, DateTimeOffset? EffectiveFrom, DateTimeOffset? ExpiresAt);

// Trusted legal authority must independently validate identities, exact private evidence, decision,
// reviewer authority and the right to see only the represented case status. Never infer from OTP.
public interface IRepresentationEvidence
{
    Task<RepresentationDecision?> ResolveTrackingAsync(RepresentationScope scope, TenantContext reviewer,
        DbTransaction transaction, CancellationToken token);

    // Recheck revocation, identity, disputes and current authority for this exact subject on every disclosure.
    Task<bool> IsTrackingCurrentAsync(RepresentationScope scope, DbTransaction transaction, CancellationToken token);
}
