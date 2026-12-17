using System.Data.Common;

namespace InsuranceClaims.Modules.Case.Contracts;

public enum CaseDuplicateDependency
{
    Assessment,
    Claim,
}

/// <summary>Checks for work that must be considered before retiring a case as a duplicate.</summary>
public interface ICaseDuplicateCheck
{
    /// <summary>The caller must have authorized and locked the case in the current tenant.</summary>
    Task<bool> HasHistoryAsync(Guid caseId, DbTransaction transaction, CancellationToken cancellationToken);
}
