using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Case.Contracts;

/// <summary>Reads advisory closure blockers for an already authorized case in the current tenant.</summary>
public interface ICaseClosureCheck
{
    Task<IReadOnlyList<string>> ListBlockersAsync(Guid caseId, CancellationToken cancellationToken, DbTransaction? transaction = null);
}

/// <summary>Verifies the approved closure basis, including exceptions and remaining obligations.</summary>
public interface ICaseClosureEvidence
{
    Task<bool> IsVerifiedAsync(TenantContext actor, Guid caseId, string caseVersion, Guid documentId, Guid documentVersionId,
        DbTransaction transaction, CancellationToken cancellationToken);
}
