namespace InsuranceClaims.Modules.Org.Persistence;

internal sealed class AuthorityDelegation
{
    public Guid DelegationId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid GranteeRoleGrantId { get; set; }
    public int GranteeRoleVersion { get; set; }
    public Guid PermissionId { get; set; }
    public Guid? SourceDelegationId { get; set; }
    public Guid? IssuingPlatformGrantId { get; set; }
    public bool MayDelegate { get; set; }
    public DateTimeOffset EffectiveFrom { get; set; }
    public DateTimeOffset EffectiveUntil { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
