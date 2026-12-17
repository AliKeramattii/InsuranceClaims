using System.Data.Common;
using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Doc.Files;

/// <summary>The tenant condition is the one <see cref="DocDbContext"/> puts on every query.</summary>
internal sealed class AssessmentFiles(DocDbContext database, ICurrentTenant tenant) : IAssessmentFiles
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

    public async Task<Dictionary<Guid, Guid>> ResolveAvailableVersionsAsync(Guid caseId, Guid assignmentId,
        Guid accountId, Guid[] attachmentIds, DbTransaction transaction, CancellationToken cancellationToken)
    {
        await using DocDbContext locked = DocDbContext.Create(transaction.Connection!, tenant);
        await locked.Database.UseTransactionAsync(transaction, cancellationToken);
        return await (
            from document in locked.Documents.FromSqlRaw("SELECT * FROM dbo.Doc_Document WITH (HOLDLOCK)")
            where document.CaseId == caseId && document.SourceAssignmentId == assignmentId
                && attachmentIds.Contains(document.DocumentId)
            join version in locked.DocumentVersions.FromSqlRaw("SELECT * FROM dbo.Doc_DocumentVersion WITH (HOLDLOCK)")
                on new { document.OwnerTenantId, document.CaseId, document.DocumentId, document.CurrentVersionId }
                equals new { version.OwnerTenantId, version.CaseId, version.DocumentId, CurrentVersionId = (Guid?)version.VersionId }
            join file in locked.FileObjects.FromSqlRaw("SELECT * FROM dbo.Doc_FileObject WITH (HOLDLOCK)")
                on new { version.OwnerTenantId, version.CaseId, version.FileId } equals new { file.OwnerTenantId, file.CaseId, file.FileId }
            where version.CreatedByAccountId == accountId && version.VersionDisposition == "Current"
                && file.AvailabilityState == "Available" && file.InspectionEvidenceRef != null
            select new { document.DocumentId, version.VersionId }).ToDictionaryAsync(
                x => x.DocumentId, x => x.VersionId, cancellationToken);
    }
}
