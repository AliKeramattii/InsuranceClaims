using InsuranceClaims.Modules.Doc.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Doc.Persistence;

internal sealed class CaseDocumentVersions(DocDbContext database) : ICaseDocumentVersions
{
    public Task<bool> IsAvailableAsync(Guid caseId, Guid documentId, Guid versionId, CancellationToken cancellationToken) =>
        (from version in database.DocumentVersions
         join document in database.Documents on new { version.OwnerTenantId, version.CaseId, version.DocumentId }
             equals new { document.OwnerTenantId, document.CaseId, document.DocumentId }
         join file in database.FileObjects on new { version.OwnerTenantId, version.CaseId, version.FileId }
             equals new { file.OwnerTenantId, file.CaseId, file.FileId }
         where version.CaseId == caseId && version.DocumentId == documentId && version.VersionId == versionId
             && document.DocumentCategory != DocumentRequestSubmission.DocumentCategory
             && version.VersionDisposition == "Current" && file.AvailabilityState == "Available"
             && file.InspectionEvidenceRef != null
         select version.VersionId).AnyAsync(cancellationToken);
}
