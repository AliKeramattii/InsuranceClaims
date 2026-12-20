using System.Data.Common;

namespace InsuranceClaims.Modules.Clm.Contracts;

public interface IClaimAudience
{
    Task<Guid[]> RequestsAsync(Guid tenantId, Guid? requestId, DbTransaction? transaction, CancellationToken token);
}
