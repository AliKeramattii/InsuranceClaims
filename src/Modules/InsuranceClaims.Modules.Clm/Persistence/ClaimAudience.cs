using System.Data.Common;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed class ClaimAudience(ClmDbContext current) : IClaimAudience
{
    public async Task<Guid[]> RequestsAsync(Guid tenantId, Guid? requestId, DbTransaction? transaction, CancellationToken token)
    {
        await using var joined = transaction == null ? null : new ClmDbContext(
            ModulePersistence.Options<ClmDbContext>(transaction.Connection!, ClmDbContext.TablePrefix), null);
        if (joined != null) await joined.Database.UseTransactionAsync(transaction!, token);
        var db = joined ?? current;
        return await db.Requests.IgnoreQueryFilters([TenantIsolation.FilterName]).AsNoTracking()
            .Where(x => x.OwnerTenantId == tenantId && (requestId == null || requestId == x.RequestId))
            .Select(x => x.RequestId).ToArrayAsync(token);
    }
}
