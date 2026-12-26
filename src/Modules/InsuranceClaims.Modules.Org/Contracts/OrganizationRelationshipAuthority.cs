using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>Evidence for a new operation based on a bilateral organization relationship.</summary>
public sealed record OrganizationRelationshipEvidence(Guid RelationshipId, Guid ProposalVersionId)
{
    public string? InsurerName { get; init; }
}
public sealed record InsurerRelationshipAccess(Guid BrokerageTenantId, Guid RelationshipId, Guid ProposalVersionId)
{
    public string? BrokerageName { get; init; }
}

public sealed record BrokerageRelationshipAccess(Guid InsurerOrganizationId, Guid RelationshipId, Guid ProposalVersionId);

public sealed record RelatedInsurer(Guid OrganizationId, string DisplayName);

/// <summary>Checks the active relationship. It does not grant access to cases or claims.</summary>
public interface IOrganizationRelationshipAuthority
{
    Task<IReadOnlyList<RelatedInsurer>> ListActiveInsurersAsync(
        Guid brokerageTenantId, CancellationToken cancellationToken);

    Task<IReadOnlyList<InsurerRelationshipAccess>> ListActiveRelationshipsForInsurerAsync(
        Guid insurerOrganizationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<BrokerageRelationshipAccess>> ListActiveRelationshipsForBrokerageAsync(
        Guid brokerageTenantId, CancellationToken cancellationToken);

    Task<OrganizationRelationshipEvidence?> LockActiveAsync(
        Guid brokerageTenantId, Guid insurerOrganizationId, DbTransaction transaction,
        CancellationToken cancellationToken);
}
