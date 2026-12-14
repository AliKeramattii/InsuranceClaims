using System.Data.Common;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Case.Cases;

internal sealed class PersonalCaseAccess(CaseDbContext database, ICaseDirectory cases, TimeProvider clock) : IPersonalCaseAccess
{
    internal const string RepresentativeRole = "Representative";

    public Task<PersonalCaseAuthority?> FindAsync(PersonalSessionScope scope, Guid caseId, CancellationToken token) =>
        ReadAsync(database, scope, caseId, token);

    public async Task<PersonalCaseAuthority?> LockAsync(PersonalSessionScope scope, Guid caseId, DbTransaction transaction,
        CancellationToken token)
    {
        if (await cases.LockAuthorizedAsync(scope.TenantId, caseId, transaction, token) is null)
        {
            return null;
        }
        await using CaseDbContext locked = CaseDbContext.Create(transaction.Connection!);
        await locked.Database.UseTransactionAsync(transaction, token);
        return await ReadAsync(locked, scope, caseId, token);
    }

    private async Task<PersonalCaseAuthority?> ReadAsync(CaseDbContext source, PersonalSessionScope scope, Guid caseId,
        CancellationToken token)
    {
        var grants = await (
            from record in RegisteredCases(source, scope.TenantId)
            join grant in CurrentGrants(source, scope.TenantId, scope.AccountId, clock.GetUtcNow())
                on new { record.OwnerTenantId, record.CaseId } equals new { grant.OwnerTenantId, grant.CaseId }
            where record.CaseId == caseId
            select new { record.State, grant.PartyId, grant.GrantId }).ToListAsync(token);
        return grants.Count == 0 ? null : new(grants[0].State, grants.ToDictionary(x => x.PartyId, x => x.GrantId));
    }

    internal static IQueryable<CaseRecord> RegisteredCases(CaseDbContext database, Guid tenantId) =>
        database.CaseRecords.IgnoreQueryFilters([TenantIsolation.FilterName]).AsNoTracking()
            .Where(record => record.OwnerTenantId == tenantId && record.RegisteredAt != null && record.State != "Draft");

    internal static IQueryable<PersonalCaseGrant> CurrentGrants(CaseDbContext database, Guid tenantId, Guid accountId,
        DateTimeOffset now)
    {
        // A direct role also establishes that the party exists: its foreign key is scoped to the case and tenant.
        var roles = database.CasePartyRoles.IgnoreQueryFilters([TenantIsolation.FilterName]);
        return database.PersonalCaseGrants.IgnoreQueryFilters([TenantIsolation.FilterName]).AsNoTracking()
            .Where(grant => grant.OwnerTenantId == tenantId && grant.AccountId == accountId && grant.RevokedAt == null
                && grant.EffectiveFrom <= now && (grant.ExpiresAt == null || now < grant.ExpiresAt)
                && roles.Any(role => role.OwnerTenantId == grant.OwnerTenantId && role.CaseId == grant.CaseId
                    && role.PartyId == grant.PartyId && role.Role != RepresentativeRole));
    }
}
