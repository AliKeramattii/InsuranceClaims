namespace InsuranceClaims.Modules.Iam.Persistence;

// Created by the governed IAM provisioning process, never by organization administration.
internal sealed class PlatformRoleGrant
{
    public Guid PlatformGrantId { get; set; }
    public Guid AccountId { get; set; }
    public Guid AuthorityDecisionId { get; set; }
    public Guid OwnerApprovalEvidenceId { get; set; }
    public Guid IdentityEvidenceId { get; set; }
    public required string RoleCode { get; set; }
    public required string GrantState { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset? EffectiveUntil { get; set; }
}
