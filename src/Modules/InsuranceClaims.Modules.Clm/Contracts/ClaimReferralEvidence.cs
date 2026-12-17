using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Clm.Contracts;

/// <summary>
/// Confirms coverage for the selected policy slot and its current case policy, including overlap decisions,
/// eligible items, recipient and required documents for exactly this draft version.
/// </summary>
public interface IClaimReferralEvidence
{
    Task<VerifiedReferralEvidence?> VerifyAsync(TenantContext actor, Guid caseId, Guid requestId, int versionNumber,
        string requestVersion, Guid insurerOrganizationId, DbTransaction transaction, CancellationToken cancellationToken);
}

public sealed record VerifiedReferralEvidence(Guid DocumentId, Guid DocumentVersionId);
