using System.Data.Common;

namespace InsuranceClaims.Modules.Case.Contracts;

/// <param name="IsDraft">Whether the case may still be changed.</param>
/// <param name="State">The state code of the case.</param>
public sealed record CaseStatus(bool IsDraft, string State)
{
    public string? LossKind { get; init; }

    /// <summary>Files may be added while the case is a draft and after it is registered (Open).</summary>
    public bool AcceptsDocuments => State is "Draft" or "Open";
}

/// <summary>
/// What the assessment of a case needs. No names or mobile numbers. The address is for the assigned
/// assessor only, never for an offer.
/// </summary>
public sealed record AssessmentCaseView(
    string State,
    bool ReviewConfirmed,
    string? AccidentKind,
    string? LossKind,
    DateTimeOffset? AccidentOccurredAt,
    string? Address,
    IReadOnlyList<string> VehicleModels);

/// <summary>What other modules may ask about a case. Only cases of the current tenant exist here.</summary>
public interface ICaseDirectory
{
    /// <summary>Null for a case that does not exist or belongs to another tenant.</summary>
    Task<CaseStatus?> FindAsync(Guid caseId, CancellationToken cancellationToken);

    /// <summary>Reads the current tenant's case under an update lock held by the caller's transaction.</summary>
    Task<CaseStatus?> LockAsync(Guid caseId, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>Locks a case after the caller has independently authorized the owner and case from an addressed resource.</summary>
    Task<CaseStatus?> LockAuthorizedAsync(Guid ownerTenantId, Guid caseId, DbTransaction transaction,
        CancellationToken cancellationToken);

    /// <summary>Null for a case that does not exist or belongs to another tenant.</summary>
    Task<AssessmentCaseView?> FindForAssessmentAsync(Guid caseId, CancellationToken cancellationToken);

    /// <summary>True if every one of these is a party of that case of the current tenant.</summary>
    Task<bool> AreAllPartiesAsync(
        Guid caseId, IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken);
}
