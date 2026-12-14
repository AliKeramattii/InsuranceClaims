using System.Data.Common;

namespace InsuranceClaims.Modules.Asm.Contracts;

/// <summary>Resolves an approved report version within the current tenant and case.</summary>
public interface IApprovedAssessmentReports
{
    Task<bool> IsApprovedAsync(Guid caseId, Guid assignmentId, int versionNumber, CancellationToken cancellationToken);

    Task<bool> IsApprovedReassessmentAsync(Guid caseId, Guid assignmentId, int versionNumber,
        Guid previousAssignmentId, int previousVersion, CancellationToken cancellationToken);
}

/// <summary>What the module holding the files may ask about an assignment of the current tenant.</summary>
public interface IAssignmentAccess
{
    /// <summary>The case of an assignment that this account holds and that is still active; otherwise null.</summary>
    Task<Guid?> FindActiveCaseAsync(Guid assignmentId, Guid accountId, CancellationToken cancellationToken,
        DbTransaction? transaction = null);
}

/// <summary>Implemented by the module that owns the files; this module does not reference it.</summary>
public interface IAssessmentFiles
{
    /// <summary>True if this account uploaded every attachment through the specified assignment.</summary>
    Task<bool> AreAllUploadedByAsync(
        Guid caseId, Guid assignmentId, IReadOnlyCollection<Guid> attachmentIds, Guid accountId, CancellationToken cancellationToken);

    /// <summary>True if every attachment belongs to the assignment and its current version has passed the scan.</summary>
    Task<bool> AreAllAvailableAsync(
        Guid caseId, Guid assignmentId, IReadOnlyCollection<Guid> attachmentIds, CancellationToken cancellationToken);
}
