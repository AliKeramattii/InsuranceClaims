using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>Evidence for a new operation based on a bilateral organization relationship.</summary>
public sealed record OrganizationRelationshipEvidence(Guid RelationshipId, Guid ProposalVersionId);

/// <summary>Checks the active relationship. It does not grant access to cases or claims.</summary>
public interface IOrganizationRelationshipAuthority
{
    Task<OrganizationRelationshipEvidence?> LockActiveAsync(
        Guid brokerageTenantId, Guid insurerOrganizationId, DbTransaction transaction,
        CancellationToken cancellationToken);
}
