using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

/// <summary>
/// Which memberships an account may sign in with. The conditions are those of
/// <see cref="TenantContextAccessor"/>, which checks them again on every tenant request.
/// </summary>
internal sealed class StaffMembershipDirectory(
    OrgDbContext database, TimeProvider clock, MembershipAuthorityReader authority) : IStaffMembershipDirectory, IBrokerageTenantDirectory
{
    public async Task<bool> RequiresMfaAsync(Guid membershipId, CancellationToken cancellationToken) =>
        (await authority.ReadAsync(membershipId, cancellationToken)).RequiresMfa;

    public Task<Guid?> FindTenantAsync(Guid organizationId, CancellationToken cancellationToken) =>
        database.BrokerageTenants
            .Where(x => x.OrganizationId == organizationId)
            .Select(x => (Guid?)x.TenantId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> LockActiveAsync(Guid accountId, Guid membershipId, Guid organizationId,
        DateTimeOffset verifiedAt, DbTransaction transaction, CancellationToken token)
    {
        await using var locked = OrgDbContext.Create(transaction.Connection!);
        await locked.Database.UseTransactionAsync(transaction, token);
        if (!await locked.Organizations.FromSql($"""
            SELECT * FROM dbo.Org_Organization WITH (HOLDLOCK) WHERE OrganizationId = {organizationId}
            """).AnyAsync(x => x.AccessState == "Active" && x.StateEffectiveAt <= verifiedAt, token))
        {
            return false;
        }

        DateTimeOffset now = clock.GetUtcNow();
        return await locked.Memberships.FromSql($"""
            SELECT * FROM dbo.Org_Membership WITH (HOLDLOCK) WHERE MembershipId = {membershipId}
            """).AnyAsync(x => x.OrganizationId == organizationId && x.AccountId == accountId
                && x.MembershipState == "Active" && x.EffectiveFrom <= now
                && (x.EffectiveUntil == null || x.EffectiveUntil > now), token);
    }

    public async Task<IReadOnlyList<StaffMembership>> FindActiveAsync(
        Guid accountId, CancellationToken cancellationToken, Guid? organizationId = null)
    {
        DateTimeOffset now = clock.GetUtcNow();

        return await (
            from membership in database.Memberships
            join organization in database.Organizations
                on membership.OrganizationId equals organization.OrganizationId
            where membership.AccountId == accountId
                && (organizationId == null || membership.OrganizationId == organizationId)
                && membership.MembershipState == "Active"
                && membership.EffectiveFrom != null && membership.EffectiveFrom <= now
                && (membership.EffectiveUntil == null || now < membership.EffectiveUntil)
                && organization.AccessState == "Active"
            orderby organization.DisplayName, membership.MembershipId
            select new StaffMembership(
                membership.MembershipId, organization.OrganizationId, organization.DisplayName))
            .ToListAsync(cancellationToken);
    }
}
