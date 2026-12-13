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
    Task<Guid?> FindActiveCaseAsync(Guid assignmentId, Guid accountId, CancellationToken cancellationToken);
}

/// <summary>Implemented by the module that owns the files; this module does not reference it.</summary>
public interface IAssessmentFiles
{
    /// <summary>True if this account uploaded every one of these attachments to that case.</summary>
    Task<bool> AreAllUploadedByAsync(
        Guid caseId, IReadOnlyCollection<Guid> attachmentIds, Guid accountId, CancellationToken cancellationToken);

    /// <summary>True if every one of these attachments of that case has passed the scan.</summary>
    Task<bool> AreAllAvailableAsync(
        Guid caseId, IReadOnlyCollection<Guid> attachmentIds, CancellationToken cancellationToken);
}
