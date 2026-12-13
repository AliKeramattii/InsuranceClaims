using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Clm.Contracts;

/// <summary>Verifies the approved cancellation evidence and any unresolved blockers in the caller's transaction.</summary>
public interface IClaimCancellationAuthority
{
    Task<bool> IsAuthorizedAsync(TenantContext actor, Guid caseId, Guid requestId, string requestVersion,
        DbTransaction transaction, CancellationToken cancellationToken);
}
