using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>Checks whether the owner brokerage may accept operational writes.</summary>
public interface IBrokerageActivity
{
    Task<Guid?> ActiveOrganizationAsync(Guid tenantId, CancellationToken token);
    Task<bool> IsActiveAsync(Guid tenantId, CancellationToken token);
    Task<bool> LockActiveAsync(Guid tenantId, DbTransaction transaction, CancellationToken token);
}
