using System.Data.Common;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Org.Persistence;

internal sealed class OrgDbContext(DbContextOptions<OrgDbContext> options) : DbContext(options)
{
    internal const string TablePrefix = "Org_";

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<BrokerageTenant> BrokerageTenants => Set<BrokerageTenant>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<OrganizationRole> OrganizationRoles => Set<OrganizationRole>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<MembershipRoleGrant> MembershipRoleGrants => Set<MembershipRoleGrant>();

    internal static OrgDbContext Create(string connectionString) =>
        new(ModulePersistence.Options<OrgDbContext>(connectionString, TablePrefix));

    internal static OrgDbContext Create(DbConnection connection) =>
        new(ModulePersistence.Options<OrgDbContext>(connection, TablePrefix));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Organization>(organization =>
        {
            organization.HasKey(x => x.OrganizationId);
            organization.Property(x => x.OrganizationType).IsCode();
            organization.Property(x => x.DisplayName).HasMaxLength(200);
            organization.Property(x => x.AccessState).IsCode();
            organization.Property(x => x.SuspensionKind).IsCode();
            organization.Property(x => x.RowVersion).IsRowVersion();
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

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class OrgDbContextFactory : IDesignTimeDbContextFactory<OrgDbContext>
{
    public OrgDbContext CreateDbContext(string[] args) =>
        OrgDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
