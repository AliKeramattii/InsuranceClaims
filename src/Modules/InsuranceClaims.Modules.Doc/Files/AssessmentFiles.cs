using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Doc.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Doc.Files;

/// <summary>The tenant condition is the one <see cref="DocDbContext"/> puts on every query.</summary>
internal sealed class AssessmentFiles(DocDbContext database) : IAssessmentFiles
{
    public async Task<bool> AreAllUploadedByAsync(
        Guid caseId, IReadOnlyCollection<Guid> attachmentIds, Guid accountId, CancellationToken cancellationToken)
    {
        Guid[] wanted = [.. attachmentIds.Distinct()];
        return await database.DocumentVersions.AsNoTracking()
            .Where(x => x.CaseId == caseId && x.CreatedByAccountId == accountId && wanted.Contains(x.DocumentId))
            .Select(x => x.DocumentId)
            .Distinct()
            .CountAsync(cancellationToken) == wanted.Length;
    }

    public async Task<bool> AreAllAvailableAsync(
        Guid caseId, IReadOnlyCollection<Guid> attachmentIds, CancellationToken cancellationToken)
    {
        Guid[] wanted = [.. attachmentIds.Distinct()];
        return await (
            from document in database.Documents.AsNoTracking()
            where document.CaseId == caseId && wanted.Contains(document.DocumentId)
            join version in database.DocumentVersions
                on new { document.DocumentId, VersionId = document.CurrentVersionId }
                equals new { version.DocumentId, VersionId = (Guid?)version.VersionId }
            join file in database.FileObjects
                on new { version.CaseId, version.FileId } equals new { file.CaseId, file.FileId }
            where file.AvailabilityState == "Available"
            select document.DocumentId)
            .CountAsync(cancellationToken) == wanted.Length;
    }
}
