using System.Data.Common;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Doc.Persistence;

internal sealed class DocumentClosureCheck(DocDbContext currentDatabase, ICurrentTenant tenant) : ICaseClosureCheck
{
    public async Task<IReadOnlyList<string>> ListBlockersAsync(Guid caseId, CancellationToken cancellationToken,
        DbTransaction? transaction = null)
    {
        await using DocDbContext? locked = transaction is null ? null : DocDbContext.Create(transaction.Connection!, tenant);
        if (locked is not null)
        {
            await locked.Database.UseTransactionAsync(transaction!, cancellationToken);
        }
        DocDbContext database = locked ?? currentDatabase;
        var accepted =
            from review in database.DocumentRequestItemReviews
            join version in database.DocumentVersions on new { review.OwnerTenantId, review.CaseId, review.DocumentId, review.VersionId }
                equals new { version.OwnerTenantId, version.CaseId, version.DocumentId, version.VersionId }
            join file in database.FileObjects on new { version.OwnerTenantId, version.CaseId, version.FileId }
                equals new { file.OwnerTenantId, file.CaseId, file.FileId }
            where review.CaseId == caseId && review.Outcome == "Accepted" && version.VersionDisposition != "Voided"
                && file.AvailabilityState == "Available" && file.InspectionEvidenceRef != null
                && !database.DocumentRequestItemReviews.Any(later => later.CaseId == caseId
                    && later.RequestId == review.RequestId && later.ItemId == review.ItemId && later.Sequence > review.Sequence)
            select review;
        bool pending = await (
            from request in database.DocumentRequests
            join item in database.DocumentRequestItems on new { request.OwnerTenantId, request.CaseId, request.RequestId }
                equals new { item.OwnerTenantId, item.CaseId, item.RequestId }
            where request.CaseId == caseId && request.State == "Open" && item.IsRequired != false
                && !accepted.Any(review => review.RequestId == item.RequestId && review.ItemId == item.ItemId)
            select item.ItemId).AnyAsync(cancellationToken);
        return pending ? ["required_documents_open"] : [];
    }
}
