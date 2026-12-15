using System.Data.Common;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Org.Persistence;

internal sealed class OrgDbContext(DbContextOptions<OrgDbContext> options) : DbContext(options)
{
    internal const string TablePrefix = "Org_";

    public DbSet<AuthorityDelegation> AuthorityDelegations => Set<AuthorityDelegation>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationAccessChange> OrganizationAccessChanges => Set<OrganizationAccessChange>();
    public DbSet<SubscriptionRecord> SubscriptionRecords => Set<SubscriptionRecord>();
    public DbSet<BrokerageTenant> BrokerageTenants => Set<BrokerageTenant>();
    public DbSet<TenantDomain> TenantDomains => Set<TenantDomain>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<OrganizationRole> OrganizationRoles => Set<OrganizationRole>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<MembershipRoleGrant> MembershipRoleGrants => Set<MembershipRoleGrant>();
    public DbSet<OrganizationRelationship> OrganizationRelationships => Set<OrganizationRelationship>();
    public DbSet<RelationshipApproval> RelationshipApprovals => Set<RelationshipApproval>();

    internal static OrgDbContext Create(string connectionString) =>
        new(ModulePersistence.Options<OrgDbContext>(connectionString, TablePrefix));

    internal static OrgDbContext Create(DbConnection connection) =>
        new(ModulePersistence.Options<OrgDbContext>(connection, TablePrefix));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new AuthorityDelegationMapping());

        modelBuilder.Entity<Organization>(organization =>
        {
            organization.HasKey(x => x.OrganizationId);
            organization.Property(x => x.OrganizationType).IsCode();
            organization.Property(x => x.DisplayName).HasMaxLength(200);
            organization.Property(x => x.AccessState).IsCode();
            organization.Property(x => x.SuspensionKind).IsCode();
            organization.Property(x => x.RowVersion).IsRowVersion();
            organization.HasIndex(x => x.OrganizationType);
            organization.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Org_Organization_Type",
                    "[OrganizationType] IN ('Brokerage','InsuranceCompany')");
                t.HasCheckConstraint("CK_Org_Organization_State",
                    "[AccessState] IN ('Active','Suspended','Inactive')");
                t.HasCheckConstraint("CK_Org_Organization_Suspension",
                    "([AccessState] = 'Suspended' AND [SuspensionKind] IS NOT NULL AND [SuspensionKind] IN ('Commercial','Security')) OR ([AccessState] <> 'Suspended' AND [SuspensionKind] IS NULL)");
            });
        });

        modelBuilder.Entity<OrganizationAccessChange>(change =>
        {
            change.HasKey(x => new { x.OrganizationId, x.ChangeId });
            change.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            change.Property(x => x.AccessState).IsCode();
            change.Property(x => x.SuspensionKind).IsCode();
            change.Property(x => x.OrganizationVersion).HasColumnType("binary(8)");
            change.ToTable(table =>
            {
                table.HasCheckConstraint("CK_Org_OrganizationAccessChange_State", "[AccessState] IN ('Active','Suspended')");
                table.HasCheckConstraint("CK_Org_OrganizationAccessChange_Kind", "[SuspensionKind] IN ('Commercial','Security')");
            });
        });

        modelBuilder.Entity<SubscriptionRecord>(subscription =>
        {
            subscription.HasKey(x => x.SubscriptionRecordId);
            subscription.HasOne<Organization>().WithMany()
                .HasForeignKey(x => new { x.OrganizationId, x.OrganizationType })
                .HasPrincipalKey(x => new { x.OrganizationId, x.OrganizationType });
            subscription.Property(x => x.OrganizationType).IsCode();
            subscription.Property(x => x.SubscriptionStatus).IsCode();
            subscription.Property(x => x.RowVersion).IsRowVersion();
            subscription.HasIndex(x => new { x.OrganizationId, x.VersionNumber }).IsUnique();
            subscription.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Org_SubscriptionRecord_Brokerage", "[OrganizationType] = 'Brokerage'");
                t.HasCheckConstraint("CK_Org_SubscriptionRecord_Period", "[PeriodStart] < [PeriodEnd]");
                t.HasCheckConstraint("CK_Org_SubscriptionRecord_Version", "[VersionNumber] > 0");
            });
        });

        modelBuilder.Entity<BrokerageTenant>(tenant =>
        {
            tenant.HasKey(x => x.TenantId);
            tenant.Property(x => x.OrganizationType).IsCode();
            tenant.HasOne<Organization>().WithMany()
                .HasForeignKey(x => new { x.OrganizationId, x.OrganizationType })
                .HasPrincipalKey(x => new { x.OrganizationId, x.OrganizationType });
            tenant.HasIndex(x => x.OrganizationId).IsUnique();
            tenant.ToTable(t => t.HasCheckConstraint(
                "CK_Org_BrokerageTenant_Type", "[OrganizationType] = 'Brokerage'"));
        });

        modelBuilder.Entity<TenantDomain>(domain =>
        {
            domain.HasKey(x => x.Hostname);
            domain.Property(x => x.Hostname).HasMaxLength(253).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
            domain.Property(x => x.DomainId).HasDefaultValueSql("NEWID()");
            domain.HasIndex(x => x.DomainId).IsUnique();
            domain.Property(x => x.RowVersion).IsRowVersion();
            domain.HasOne<BrokerageTenant>().WithMany().HasForeignKey(x => x.TenantId);
            domain.ToTable(t => t.HasCheckConstraint("CK_Org_TenantDomain_Hostname",
                "DATALENGTH([Hostname]) = LEN([Hostname]) AND [Hostname] LIKE '%.%' "
                + "AND [Hostname] NOT LIKE '%[^a-z0-9.-]%' "
                + "AND [Hostname] NOT LIKE '[.-]%' AND [Hostname] NOT LIKE '%[.-]' "
                + "AND [Hostname] NOT LIKE '%..%' AND [Hostname] NOT LIKE '%.-%' AND [Hostname] NOT LIKE '%-.%' "
                + "AND [Hostname] NOT LIKE '%' + REPLICATE('[a-z0-9-]', 64) + '%'"));
        });

        modelBuilder.Entity<Membership>(membership =>
        {
            membership.HasKey(x => x.MembershipId);
            membership.Property(x => x.MembershipState).IsCode();
            membership.Property(x => x.RowVersion).IsRowVersion();
            membership.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            // Not unique: how a repeated membership is recorded is still open (Q-004).
            membership.HasIndex(x => new { x.AccountId, x.OrganizationId });
            membership.ToTable(t => t.HasCheckConstraint(
                "CK_Org_Membership_State", "[MembershipState] IN ('Active','Suspended','Inactive')"));
        });

        modelBuilder.Entity<OrganizationRole>(role =>
        {
            role.HasKey(x => x.RoleId);
            role.Property(x => x.RoleTypeCode).IsCode(64);
            role.Property(x => x.RoleState).IsCode();
            role.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            role.ToTable(t => t.HasCheckConstraint(
                "CK_Org_OrganizationRole_State", "[RoleState] IN ('Active','Retired')"));
        });

        modelBuilder.Entity<Permission>(permission =>
        {
            permission.HasKey(x => x.PermissionId);
            permission.Property(x => x.OperationCode).IsCode(64);
            permission.Property(x => x.PermittedResourceKind).IsCode(64);
            permission.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            permission.HasIndex(x => new
            {
                x.OrganizationId,
                x.OperationCode,
                x.PermittedResourceKind,
                x.PermissionPolicyVersion,
            }).IsUnique();
        });

        modelBuilder.Entity<RolePermission>(link =>
        {
            link.HasKey(x => x.RolePermissionId);
            link.HasOne<OrganizationRole>().WithMany()
                .HasForeignKey(x => new { x.OrganizationId, x.RoleId })
                .HasPrincipalKey(x => new { x.OrganizationId, x.RoleId });
            link.HasOne<Permission>().WithMany()
                .HasForeignKey(x => new { x.OrganizationId, x.PermissionId })
                .HasPrincipalKey(x => new { x.OrganizationId, x.PermissionId });
            link.HasIndex(x => new { x.RoleId, x.PermissionId, x.RoleVersion }).IsUnique();
        });

        modelBuilder.Entity<MembershipRoleGrant>(grant =>
        {
            grant.HasKey(x => x.RoleGrantId);
            grant.Property(x => x.GrantState).IsCode();
            grant.Property(x => x.RowVersion).IsRowVersion();
            grant.HasOne<Membership>().WithMany()
                .HasForeignKey(x => new { x.OrganizationId, x.MembershipId })
                .HasPrincipalKey(x => new { x.OrganizationId, x.MembershipId });
            grant.HasOne<OrganizationRole>().WithMany()
                .HasForeignKey(x => new { x.OrganizationId, x.RoleId })
                .HasPrincipalKey(x => new { x.OrganizationId, x.RoleId });
            grant.HasIndex(x => new { x.MembershipId, x.GrantState });
            grant.ToTable(t => t.HasCheckConstraint(
                "CK_Org_MembershipRoleGrant_State",
                "[GrantState] IN ('Active','Suspended','Revoked','Expired')"));
        });

        modelBuilder.Entity<OrganizationRelationship>(relationship =>
        {
            relationship.HasKey(x => x.OrganizationRelationshipId);
            relationship.Property(x => x.RelationshipState).IsCode();
            relationship.Property(x => x.BrokerageOrganizationType).IsCode();
            relationship.Property(x => x.InsurerOrganizationType).IsCode();
            relationship.Property(x => x.RowVersion).IsRowVersion();
            relationship.HasOne<Organization>().WithMany()
                .HasForeignKey(x => new { x.BrokerageOrganizationId, x.BrokerageOrganizationType })
                .HasPrincipalKey(x => new { x.OrganizationId, x.OrganizationType });
            relationship.HasOne<Organization>().WithMany()
                .HasForeignKey(x => new { x.InsurerOrganizationId, x.InsurerOrganizationType })
                .HasPrincipalKey(x => new { x.OrganizationId, x.OrganizationType });
            relationship.HasIndex(x => new { x.BrokerageOrganizationId, x.InsurerOrganizationId })
                .IsUnique().HasFilter("[RelationshipState] = 'Active'");
            relationship.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Org_Relationship_OrganizationTypes",
                    "[BrokerageOrganizationType] = 'Brokerage' AND [InsurerOrganizationType] = 'InsuranceCompany'");
                t.HasCheckConstraint("CK_Org_Relationship_State",
                    "[RelationshipState] IN ('Pending','Active','Suspended','Ended')");
                t.HasCheckConstraint("CK_Org_Relationship_EffectivePeriod",
                    "([RelationshipState] <> 'Active' OR [EffectiveFrom] IS NOT NULL) "
                    + "AND ([EffectiveUntil] IS NULL OR ([EffectiveFrom] IS NOT NULL AND [EffectiveFrom] < [EffectiveUntil]))");
            });
        });

        modelBuilder.Entity<RelationshipApproval>(approval =>
        {
            approval.HasKey(x => x.RelationshipApprovalId);
            approval.Property(x => x.ApprovalSide).IsCode();
            approval.Property(x => x.ApprovalOutcome).IsCode();
            approval.HasOne<OrganizationRelationship>().WithMany()
                .HasForeignKey(x => new { x.RelationshipId, x.ProposalVersionId, x.BrokerageOrganizationId, x.InsurerOrganizationId })
                .HasPrincipalKey(x => new { x.OrganizationRelationshipId, x.ProposalVersionId, x.BrokerageOrganizationId, x.InsurerOrganizationId });
            approval.HasOne<Membership>().WithMany()
                .HasForeignKey(x => new { x.ApproverOrganizationId, x.ApproverMembershipId })
                .HasPrincipalKey(x => new { x.OrganizationId, x.MembershipId });
            approval.HasIndex(x => new { x.RelationshipId, x.ProposalVersionId, x.ApprovalSide }).IsUnique();
            approval.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Org_RelationshipApproval_Side",
                    "([ApprovalSide] = 'Brokerage' AND [ApproverOrganizationId] = [BrokerageOrganizationId]) "
                    + "OR ([ApprovalSide] = 'Insurer' AND [ApproverOrganizationId] = [InsurerOrganizationId])");
                t.HasCheckConstraint("CK_Org_RelationshipApproval_Outcome",
                    "[ApprovalOutcome] IN ('Approved','Rejected')");
            });
        });

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class OrgDbContextFactory : IDesignTimeDbContextFactory<OrgDbContext>
{
    public OrgDbContext CreateDbContext(string[] args) =>
        OrgDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
