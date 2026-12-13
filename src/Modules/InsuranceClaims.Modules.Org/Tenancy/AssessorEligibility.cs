using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal sealed class AssessorEligibility(IStaffAccountDirectory accounts, TimeProvider clock) : IAssessorEligibility
{
    public async Task<bool> HasEligibleAssessorAsync(
        Guid brokerageTenantId, Guid? accountId, DbTransaction transaction, CancellationToken cancellationToken)
    {
        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The operation needs an active transaction.");
        await using OrgDbContext database = OrgDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();

        var candidates =
            from tenant in database.BrokerageTenants.FromSqlRaw("SELECT * FROM dbo.Org_BrokerageTenant WITH (HOLDLOCK)")
            join organization in database.Organizations.FromSqlRaw("SELECT * FROM dbo.Org_Organization WITH (HOLDLOCK)")
                on tenant.OrganizationId equals organization.OrganizationId
            join member in database.Memberships.FromSqlRaw("SELECT * FROM dbo.Org_Membership WITH (HOLDLOCK)")
                on organization.OrganizationId equals member.OrganizationId
            where tenant.TenantId == brokerageTenantId
                && organization.AccessState == "Active"
                && member.MembershipState == "Active"
                && member.EffectiveFrom != null && member.EffectiveFrom <= now
                && (member.EffectiveUntil == null || now < member.EffectiveUntil)
                && (accountId == null || member.AccountId == accountId)
            select member;

        var permissions =
            from grant in database.MembershipRoleGrants.FromSqlRaw("SELECT * FROM dbo.Org_MembershipRoleGrant WITH (HOLDLOCK)")
            join role in database.OrganizationRoles.FromSqlRaw("SELECT * FROM dbo.Org_OrganizationRole WITH (HOLDLOCK)")
                on grant.RoleId equals role.RoleId
            join link in database.RolePermissions.FromSqlRaw("SELECT * FROM dbo.Org_RolePermission WITH (HOLDLOCK)")
                on role.RoleId equals link.RoleId
            join permission in database.Permissions.FromSqlRaw("SELECT * FROM dbo.Org_Permission WITH (HOLDLOCK)")
                on link.PermissionId equals permission.PermissionId
            where grant.GrantState == "Active"
                && grant.EffectiveFrom != null && grant.EffectiveFrom <= now
                && (grant.EffectiveUntil == null || now < grant.EffectiveUntil)
                && role.RoleState == "Active"
                && role.RoleTypeCode == RoleTypes.Assessor
                && link.RoleVersion == role.RolePolicyVersion
                && (link.EffectiveUntil == null || now < link.EffectiveUntil)
            select new { grant.MembershipId, permission.OperationCode, permission.PermittedResourceKind };

        TenantOperation respond = TenantOperations.RespondToAssessmentOffers;
        TenantOperation work = TenantOperations.WorkOnAssignments;
        Guid[] eligible = await candidates
            .Where(member => permissions.Any(held => held.MembershipId == member.MembershipId
                && held.OperationCode == respond.Code && held.PermittedResourceKind == respond.ResourceKind)
                && permissions.Any(held => held.MembershipId == member.MembershipId
                    && held.OperationCode == work.Code && held.PermittedResourceKind == work.ResourceKind))
            .Select(member => member.AccountId).Distinct().ToArrayAsync(cancellationToken);

        return eligible.Length > 0
            && await accounts.HasAnyActiveStaffAsync(eligible, transaction, cancellationToken);
    }
}
