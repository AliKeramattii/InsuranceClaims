using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Doc.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Doc.Files;

/// <summary>The tenant condition is the one <see cref="DocDbContext"/> puts on every query.</summary>
internal sealed class AssessmentFiles(DocDbContext database) : IAssessmentFiles
{
    public async Task<bool> AreAllUploadedByAsync(
        Guid caseId, Guid assignmentId, IReadOnlyCollection<Guid> attachmentIds, Guid accountId, CancellationToken cancellationToken)
    {
        Guid[] wanted = [.. attachmentIds.Distinct()];
        return await (from document in database.Documents
                      where document.CaseId == caseId && document.SourceAssignmentId == assignmentId && wanted.Contains(document.DocumentId)
                      join version in database.DocumentVersions
                          on new { document.OwnerTenantId, document.CaseId, document.DocumentId, document.CurrentVersionId }
                          equals new { version.OwnerTenantId, version.CaseId, version.DocumentId, CurrentVersionId = (Guid?)version.VersionId }
                      where version.CreatedByAccountId == accountId && version.VersionDisposition == "Current"
                      select document.DocumentId).CountAsync(cancellationToken) == wanted.Length;
    }

    public async Task<bool> AreAllAvailableAsync(
        Guid caseId, Guid assignmentId, IReadOnlyCollection<Guid> attachmentIds, CancellationToken cancellationToken)
    {
        Guid[] wanted = [.. attachmentIds.Distinct()];
        return await (
            from document in database.Documents.AsNoTracking()
            where document.CaseId == caseId && document.SourceAssignmentId == assignmentId && wanted.Contains(document.DocumentId)
            join version in database.DocumentVersions
                on new { document.OwnerTenantId, document.CaseId, document.DocumentId, document.CurrentVersionId }
                equals new { version.OwnerTenantId, version.CaseId, version.DocumentId, CurrentVersionId = (Guid?)version.VersionId }
            join file in database.FileObjects
                on new { version.OwnerTenantId, version.CaseId, version.FileId } equals new { file.OwnerTenantId, file.CaseId, file.FileId }
            where version.VersionDisposition == "Current" && file.AvailabilityState == "Available" && file.InspectionEvidenceRef != null
            select document.DocumentId)
            .CountAsync(cancellationToken) == wanted.Length;
    }
}
