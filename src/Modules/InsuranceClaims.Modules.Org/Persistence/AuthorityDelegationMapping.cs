using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InsuranceClaims.Modules.Org.Persistence;

internal sealed class AuthorityDelegationMapping : IEntityTypeConfiguration<AuthorityDelegation>
{
    public void Configure(EntityTypeBuilder<AuthorityDelegation> entry)
    {
        entry.HasKey(x => new { x.OrganizationId, x.DelegationId });
        entry.Property(x => x.RowVersion).IsRowVersion();
        entry.HasOne<MembershipRoleGrant>().WithMany()
            .HasForeignKey(x => new { x.OrganizationId, x.GranteeRoleGrantId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.RoleGrantId });
        entry.HasOne<Permission>().WithMany()
            .HasForeignKey(x => new { x.OrganizationId, x.PermissionId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.PermissionId });
        entry.HasOne<AuthorityDelegation>().WithMany()
            .HasForeignKey(x => new { x.OrganizationId, x.PermissionId, x.SourceDelegationId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.PermissionId, x.DelegationId });
        entry.HasIndex(x => new { x.OrganizationId, x.GranteeRoleGrantId, x.PermissionId, x.MayDelegate });
        entry.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Org_AuthorityDelegation_Interval", "[EffectiveUntil] > [EffectiveFrom]");
            t.HasCheckConstraint("CK_Org_AuthorityDelegation_Source", """
                ([SourceDelegationId] IS NULL AND [IssuingPlatformGrantId] IS NOT NULL)
                OR ([SourceDelegationId] IS NOT NULL AND [SourceDelegationId] <> [DelegationId]
                    AND [IssuingPlatformGrantId] IS NULL AND [MayDelegate] = 0)
                """);
        });
    }
}
