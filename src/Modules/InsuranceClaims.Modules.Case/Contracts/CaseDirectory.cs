namespace InsuranceClaims.Modules.Case.Contracts;

/// <param name="IsDraft">Whether the case may still be changed.</param>
public sealed record CaseStatus(bool IsDraft);

/// <summary>What other modules may ask about a case. Only cases of the current tenant exist here.</summary>
public interface ICaseDirectory
{
    /// <summary>Null for a case that does not exist or belongs to another tenant.</summary>
    Task<CaseStatus?> FindAsync(Guid caseId, CancellationToken cancellationToken);
}
