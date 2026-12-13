using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Clm.Contracts;

public interface IClaimDispositionEvidence
{
    Task<bool> IsVerifiedAsync(TenantContext actor, Guid caseId, Guid requestId, int versionNumber, string outcome,
        Guid evidenceDocumentId, Guid evidenceVersionId, DbTransaction transaction, CancellationToken cancellationToken);
}
