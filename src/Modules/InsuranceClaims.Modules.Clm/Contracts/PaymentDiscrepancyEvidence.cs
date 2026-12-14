using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Clm.Contracts;

/// <summary>Confirms the report is resolved by the exact evidence and requires no financial adjustment.</summary>
public interface IPaymentDiscrepancyEvidence
{
    Task<bool> IsVerifiedAsync(TenantContext actor, Guid caseId, Guid requestId, Guid paymentId, Guid discrepancyId,
        int paymentVersion, Guid documentId, Guid versionId, DbTransaction transaction, CancellationToken cancellationToken);
}
