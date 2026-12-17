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

public interface ICaseClosureFinancialSnapshot
{
    Task<CaseClosureFinancialSnapshot> ReadAsync(Guid caseId, DbTransaction transaction, CancellationToken cancellationToken);
}

public sealed record CaseClosureFinancialSnapshot(IReadOnlyList<CaseClosureClaimVersion> Claims,
    IReadOnlyList<CaseClosurePaymentVersion> Payments);

public sealed record CaseClosureClaimVersion(Guid RequestId, int ClaimVersionNumber, string State,
    string? Disposition, int? ApprovedAmountVersion);

public sealed record CaseClosurePaymentVersion(Guid RequestId, Guid PaymentId, int PaymentVersionNumber, string State);
