using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>Confirms the agreement and the representative's authority for one side of the exact proposal.</summary>
public interface IRelationshipApprovalEvidence
{
    Task<bool> IsVerifiedAsync(Guid accountId, Guid membershipId, Guid organizationId, Guid relationshipId, Guid proposalVersionId,
        DbTransaction transaction, CancellationToken cancellationToken);
}
