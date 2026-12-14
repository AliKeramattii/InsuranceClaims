namespace InsuranceClaims.Modules.Org.Persistence;

// Fields follow docs/tasks/TASK-025-DATA_DICTIONARY.md (E12 to E18).
// OrganizationId is repeated on the link tables so the database can reject cross-organization links (K-03).

internal sealed class Organization
{
    public Guid OrganizationId { get; set; }
    public required string OrganizationType { get; set; }
    public required string DisplayName { get; set; }
    public required string AccessState { get; set; }
    public string? SuspensionKind { get; set; }
    public Guid? InitialAdministratorGrantId { get; set; }
    public Guid? AdminNominationEvidenceId { get; set; }
    public DateTimeOffset StateEffectiveAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class BrokerageTenant
{
    public Guid TenantId { get; set; }
    public Guid OrganizationId { get; set; }

    /// <summary>Always Brokerage; part of the foreign key so an insurer can never become a tenant.</summary>
    public string OrganizationType { get; set; } = "Brokerage";

    public DateTimeOffset EstablishedAt { get; set; }
}

internal sealed class Membership
{
    public Guid MembershipId { get; set; }
    public Guid AccountId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string MembershipState { get; set; }
    public DateTimeOffset? EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveUntil { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class OrganizationRole
{
    public Guid RoleId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string RoleTypeCode { get; set; }
    public int RolePolicyVersion { get; set; }
    public required string RoleState { get; set; }
}

internal sealed class Permission
{
    public Guid PermissionId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string OperationCode { get; set; }
    public required string PermittedResourceKind { get; set; }
    public int PermissionPolicyVersion { get; set; }
    public bool DelegationEligible { get; set; }
}

internal sealed class RolePermission
{
    public Guid RolePermissionId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid RoleId { get; set; }
    public Guid PermissionId { get; set; }
    public int RoleVersion { get; set; }
    public DateTimeOffset? EffectiveUntil { get; set; }
}

internal sealed class MembershipRoleGrant
{
    public Guid RoleGrantId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid MembershipId { get; set; }
    public Guid RoleId { get; set; }
    public required string GrantState { get; set; }
    public DateTimeOffset? EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveUntil { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class OrganizationRelationship
{
    public Guid OrganizationRelationshipId { get; set; }
    public Guid BrokerageOrganizationId { get; set; }
    public string BrokerageOrganizationType { get; set; } = "Brokerage";
    public Guid InsurerOrganizationId { get; set; }
    public string InsurerOrganizationType { get; set; } = "InsuranceCompany";
    public Guid ProposalVersionId { get; set; }
    public required string RelationshipState { get; set; }
    public DateTimeOffset? EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveUntil { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class RelationshipApproval
{
    public Guid RelationshipApprovalId { get; set; }
    public Guid RelationshipId { get; set; }
    public Guid ProposalVersionId { get; set; }
    public Guid BrokerageOrganizationId { get; set; }
    public Guid InsurerOrganizationId { get; set; }
    public required string ApprovalSide { get; set; }
    public Guid ApproverOrganizationId { get; set; }
    public Guid ApproverMembershipId { get; set; }
    public required string ApprovalOutcome { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
}
