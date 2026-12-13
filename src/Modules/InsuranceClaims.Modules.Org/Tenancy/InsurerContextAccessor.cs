using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal sealed class InsurerContextAccessor(OrgDbContext database, TimeProvider clock) : ICurrentInsurer
{
    public InsurerContext? Context { get; private set; }

    internal async Task<InsurerContext?> FindCurrentAsync(
        Guid accountId, Guid membershipId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        return await (
            from member in database.Memberships
            join insurer in database.Organizations on member.OrganizationId equals insurer.OrganizationId
            where member.MembershipId == membershipId && member.AccountId == accountId
                && member.MembershipState == "Active"
                && member.EffectiveFrom != null && member.EffectiveFrom <= now
                && (member.EffectiveUntil == null || now < member.EffectiveUntil)
                && insurer.OrganizationType == "InsuranceCompany" && insurer.AccessState == "Active"
            select new InsurerContext(member.AccountId, member.MembershipId, member.OrganizationId))
            .SingleOrDefaultAsync(cancellationToken);
    }

    internal void Establish(InsurerContext context) => Context = context;
}
