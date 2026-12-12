using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal sealed class FirstBrokerage(TimeProvider clock) : IFirstBrokerage
{
    private const string Active = "Active";
    private const int PolicyVersion = 1;

    public async Task<bool> HasAdministratorAsync(DbTransaction transaction, CancellationToken cancellationToken)
    {
        await using OrgDbContext database = await EnlistAsync(transaction, cancellationToken);
        return await (
            from grant in database.MembershipRoleGrants
            join role in database.OrganizationRoles on grant.RoleId equals role.RoleId
            where role.RoleTypeCode == RoleTypes.BrokerageAdmin
            select grant.RoleGrantId)
            .AnyAsync(cancellationToken);
    }

    public async Task<NewBrokerage> CreateAsync(
        DbTransaction transaction, Guid accountId, string displayName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        await using OrgDbContext database = await EnlistAsync(transaction, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        Guid organizationId = Guid.NewGuid();
        Guid tenantId = Guid.NewGuid();
        Guid membershipId = Guid.NewGuid();

        database.Add(new Organization
        {
            OrganizationId = organizationId,
            OrganizationType = "Brokerage",
            DisplayName = displayName,
            AccessState = Active,
            StateEffectiveAt = now,
        });
        database.Add(new BrokerageTenant
        {
            TenantId = tenantId,
            OrganizationId = organizationId,
            EstablishedAt = now,
        });
        database.Add(new Membership
        {
            MembershipId = membershipId,
            AccountId = accountId,
            OrganizationId = organizationId,
            MembershipState = Active,
            EffectiveFrom = now,
        });
        Guid adminGrantId = AddRole(database, organizationId, membershipId, RoleTypes.BrokerageAdmin, [], now);
        await database.SaveChangesAsync(cancellationToken);
        return new NewBrokerage(organizationId, tenantId, membershipId, adminGrantId);
    }

    public async Task<Guid> GrantBrokerCaseAccessAsync(
        DbTransaction transaction, NewBrokerage brokerage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(brokerage);
        await using OrgDbContext database = await EnlistAsync(transaction, cancellationToken);
        Guid grantId = AddRole(
            database, brokerage.OrganizationId, brokerage.MembershipId, RoleTypes.Broker,
            [TenantOperations.ReadCase, TenantOperations.CreateDraftCase, TenantOperations.UpdateDraftCase],
            clock.GetUtcNow());
        await database.SaveChangesAsync(cancellationToken);
        return grantId;
    }

    public async Task<IReadOnlyList<AdministratorGrant>> GrantMemberAdministrationAsync(
        DbTransaction transaction, Guid accountId, CancellationToken cancellationToken)
    {
        await using OrgDbContext database = await EnlistAsync(transaction, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        var administrators = await (
            from membership in database.Memberships
            join organization in database.Organizations
                on membership.OrganizationId equals organization.OrganizationId
            join tenant in database.BrokerageTenants
                on organization.OrganizationId equals tenant.OrganizationId
            join grant in database.MembershipRoleGrants on membership.MembershipId equals grant.MembershipId
            join role in database.OrganizationRoles on grant.RoleId equals role.RoleId
            where membership.AccountId == accountId
                && membership.MembershipState == Active
                && membership.EffectiveFrom != null && membership.EffectiveFrom <= now
                && (membership.EffectiveUntil == null || now < membership.EffectiveUntil)
                && organization.AccessState == Active
                && grant.GrantState == Active
                && grant.EffectiveFrom != null && grant.EffectiveFrom <= now
                && (grant.EffectiveUntil == null || now < grant.EffectiveUntil)
                && role.RoleTypeCode == RoleTypes.BrokerageAdmin && role.RoleState == Active
            select new
            {
                organization.OrganizationId,
                tenant.TenantId,
                grant.RoleGrantId,
                role.RoleId,
                role.RolePolicyVersion,
            })
            .ToListAsync(cancellationToken);

        List<AdministratorGrant> results = [];
        foreach (var administrator in administrators)
        {
            bool added = await RoleDefinitions.LinkAsync(
                database, administrator.OrganizationId, administrator.RoleId, administrator.RolePolicyVersion,
                RoleDefinitions.MemberAdministration, cancellationToken);
            await database.SaveChangesAsync(cancellationToken);
            results.Add(new AdministratorGrant(
                administrator.OrganizationId, administrator.TenantId, administrator.RoleGrantId, added));
        }

        return results;
    }

    private static Guid AddRole(
        OrgDbContext database,
        Guid organizationId,
        Guid membershipId,
        string roleType,
        IReadOnlyList<TenantOperation> operations,
        DateTimeOffset now)
    {
        OrganizationRole role = new()
        {
            RoleId = Guid.NewGuid(),
            OrganizationId = organizationId,
            RoleTypeCode = roleType,
            RolePolicyVersion = PolicyVersion,
            RoleState = Active,
        };
        database.Add(role);

        foreach (TenantOperation operation in operations)
        {
            Permission permission = new()
            {
                PermissionId = Guid.NewGuid(),
                OrganizationId = organizationId,
                OperationCode = operation.Code,
                PermittedResourceKind = operation.ResourceKind,
                PermissionPolicyVersion = PolicyVersion,
            };
            database.Add(permission);
            database.Add(new RolePermission
            {
                RolePermissionId = Guid.NewGuid(),
                OrganizationId = organizationId,
                RoleId = role.RoleId,
                PermissionId = permission.PermissionId,
                RoleVersion = PolicyVersion,
            });
        }

        Guid grantId = Guid.NewGuid();
        database.Add(new MembershipRoleGrant
        {
            RoleGrantId = grantId,
            OrganizationId = organizationId,
            MembershipId = membershipId,
            RoleId = role.RoleId,
            GrantState = Active,
            EffectiveFrom = now,
        });
        return grantId;
    }

    private static async Task<OrgDbContext> EnlistAsync(
        DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The transaction has already ended.");
        OrgDbContext database = OrgDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        return database;
    }
}
