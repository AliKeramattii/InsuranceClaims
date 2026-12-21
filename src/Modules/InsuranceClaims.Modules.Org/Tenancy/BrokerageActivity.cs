using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal sealed class BrokerageActivity(OrgDbContext database) : IBrokerageActivity
{
    public Task<Guid?> ActiveOrganizationAsync(Guid tenantId, CancellationToken token) =>
        (from tenant in database.BrokerageTenants
         join owner in database.Organizations on tenant.OrganizationId equals owner.OrganizationId
         where tenant.TenantId == tenantId && owner.AccessState == "Active"
         select (Guid?)owner.OrganizationId).SingleOrDefaultAsync(token);

    public Task<bool> IsActiveAsync(Guid tenantId, CancellationToken token) =>
        IsActiveAsync(database, database.Organizations, tenantId, token);

    public async Task<bool> LockActiveAsync(Guid tenantId, DbTransaction transaction, CancellationToken token)
    {
        await using var locked = OrgDbContext.Create(transaction.Connection!);
        await locked.Database.UseTransactionAsync(transaction, token);
        return await IsActiveAsync(locked,
            locked.Organizations.FromSqlRaw("SELECT * FROM dbo.Org_Organization WITH (HOLDLOCK)"), tenantId, token);
    }

    private static Task<bool> IsActiveAsync(OrgDbContext source, IQueryable<Organization> organizations,
        Guid tenantId, CancellationToken token) =>
        (from tenant in source.BrokerageTenants
         join owner in organizations on tenant.OrganizationId equals owner.OrganizationId
         where tenant.TenantId == tenantId && owner.AccessState == "Active"
         select owner.OrganizationId).AnyAsync(token);
}
