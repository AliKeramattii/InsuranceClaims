namespace InsuranceClaims.Modules.Case.Contracts;

/// <param name="IsDraft">Whether the case may still be changed.</param>
/// <param name="State">The state code of the case.</param>
public sealed record CaseStatus(bool IsDraft, string State)
{
    /// <summary>Files may be added while the case is a draft and after it is registered (Open).</summary>
    public bool AcceptsDocuments => State is "Draft" or "Open";
}

/// <summary>What other modules may ask about a case. Only cases of the current tenant exist here.</summary>
public interface ICaseDirectory
{
    /// <summary>Null for a case that does not exist or belongs to another tenant.</summary>
    Task<CaseStatus?> FindAsync(Guid caseId, CancellationToken cancellationToken);

    /// <summary>True if every one of these is a party of that case of the current tenant.</summary>
    Task<bool> AreAllPartiesAsync(
        Guid caseId, IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken);
}
