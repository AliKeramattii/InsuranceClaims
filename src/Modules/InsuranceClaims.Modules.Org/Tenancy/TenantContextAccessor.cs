using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

/// <summary>
/// Holds the tenant of one request. It can only be set by verifying a membership against the
/// current records; there is no way to assign a tenant identifier directly.
/// </summary>
internal sealed class TenantContextAccessor(OrgDbContext database, TimeProvider clock) : ICurrentTenant
{
    public TenantContext? Context { get; private set; }

    /// <summary>
    /// The membership must belong to the account, be active and in effect now, and be in an active
    /// brokerage. Every suspension denies access, the commercial one too: continuing current work under
    /// it (ADR-051) needs a case-by-case grant that does not exist yet, so nothing can satisfy it.
    /// Verified once per request.
    /// </summary>
    internal async Task<bool> EstablishAsync(Guid accountId, Guid membershipId, CancellationToken cancellationToken)
    {
        if (Context is not null && Context.AccountId == accountId && Context.MembershipId == membershipId)
        {
            return true;
        }

        Context = null;
        DateTimeOffset now = clock.GetUtcNow();

        Context = await (
            from membership in database.Memberships
            join organization in database.Organizations
                on membership.OrganizationId equals organization.OrganizationId
            join tenant in database.BrokerageTenants
                on organization.OrganizationId equals tenant.OrganizationId
            where membership.MembershipId == membershipId
                && membership.AccountId == accountId
                && membership.MembershipState == "Active"
                && membership.EffectiveFrom != null && membership.EffectiveFrom <= now
                && (membership.EffectiveUntil == null || now < membership.EffectiveUntil)
                && organization.AccessState == "Active"
            select new TenantContext(
                membership.AccountId, membership.MembershipId, organization.OrganizationId, tenant.TenantId))
            .SingleOrDefaultAsync(cancellationToken);

        return Context is not null;
    }
}
