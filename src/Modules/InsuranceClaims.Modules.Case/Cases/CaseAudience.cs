using System.Data.Common;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Case.Cases;

internal sealed class CaseAudience(CaseDbContext current, TimeProvider clock) : ICaseAudience
{
    public async Task<Guid[]> EligibleCasesAsync(Guid tenantId, Guid? registeringAccount, Guid[]? candidates, DbTransaction? transaction,
        CancellationToken token)
    {
        await using var joined = transaction == null ? null : CaseDbContext.Create(transaction.Connection!);
        if (joined != null) await joined.Database.UseTransactionAsync(transaction!, token);
        var cases = PersonalCaseAccess.RegisteredCases(joined ?? current, tenantId).Where(x => x.State == "Open");
        if (candidates != null) cases = cases.Where(x => candidates.Contains(x.CaseId));
        return await (registeringAccount == null ? cases.Where(x => x.LossKind != "Bodily")
            : cases.Where(x => x.RegisteringAccountId == registeringAccount))
            .Select(x => x.CaseId).ToArrayAsync(token);
    }

    public async Task<AudienceGrant[]> CurrentAsync(Guid tenantId, string eventType, Guid? accountId,
        DbTransaction? transaction, CancellationToken token)
    {
        await using var joined = transaction == null ? null : CaseDbContext.Create(transaction.Connection!);
        if (joined != null) await joined.Database.UseTransactionAsync(transaction!, token);
        var db = joined ?? current;
        var now = clock.GetUtcNow();
        var roles = db.CasePartyRoles.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(x => x.OwnerTenantId == tenantId && x.Role != PersonalCaseAccess.RepresentativeRole);
        var grants = db.PersonalCaseGrants.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(x => x.OwnerTenantId == tenantId && (accountId == null || x.AccountId == accountId)
                && x.RevokedAt == null && x.EffectiveFrom <= now && (x.ExpiresAt == null || now < x.ExpiresAt)
                && roles.Any(r => r.CaseId == x.CaseId && r.PartyId == x.PartyId));
        var records = PersonalCaseAccess.RegisteredCases(db, tenantId);
        return await (from grant in grants
                      join row in records on grant.CaseId equals row.CaseId
                      where (eventType == "Case.Closed" ? row.State == "Closed" : row.State == "Open")
                          && (eventType != "Case.Registered" || row.RegisteringAccountId == grant.AccountId)
                      select new AudienceGrant(row.CaseId, grant.PartyId, grant.AccountId, grant.GrantId)).ToArrayAsync(token);
    }
}
