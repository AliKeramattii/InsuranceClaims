using System.Data.Common;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Doc.Persistence;

internal sealed class RequestAudience(DocDbContext current) : IRequestAudience
{
    public async Task<AddressedItem[]> OpenAsync(Guid tenantId, Guid? requestId, DbTransaction? transaction,
        CancellationToken token)
    {
        await using var joined = transaction == null ? null : DocDbContext.Create(transaction.Connection!);
        if (joined != null) await joined.Database.UseTransactionAsync(transaction!, token);
        var db = joined ?? current;
        var requests = db.DocumentRequests.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(x => x.OwnerTenantId == tenantId && x.State == "Open" && (requestId == null || x.RequestId == requestId));
        return await db.DocumentRequestItems.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(x => x.OwnerTenantId == tenantId && x.RecipientPartyId != null
                && requests.Any(r => r.CaseId == x.CaseId && r.RequestId == x.RequestId))
            .Select(x => new AddressedItem(x.RequestId, x.CaseId, x.RecipientPartyId!.Value)).ToArrayAsync(token);
    }

    public async Task<ReviewedResponse[]> ReviewedAsync(Guid tenantId, Guid? versionId, Guid? accountId,
        DbTransaction? transaction, CancellationToken token)
    {
        await using var joined = transaction == null ? null : DocDbContext.Create(transaction.Connection!);
        if (joined != null) await joined.Database.UseTransactionAsync(transaction!, token);
        var db = joined ?? current;
        var submissions = db.DocumentRequestSubmissions.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(x => x.OwnerTenantId == tenantId);
        var reviews = db.DocumentRequestItemReviews.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(x => x.OwnerTenantId == tenantId);
        var versions = db.DocumentVersions.IgnoreQueryFilters([TenantIsolation.FilterName]).Where(x => x.OwnerTenantId == tenantId);
        var files = db.FileObjects.IgnoreQueryFilters([TenantIsolation.FilterName]).Where(x => x.OwnerTenantId == tenantId);
        return await (
            from s in submissions
            join v in versions on new { s.CaseId, s.DocumentId, s.VersionId } equals new { v.CaseId, v.DocumentId, v.VersionId }
            join f in files on new { v.CaseId, v.FileId } equals new { f.CaseId, f.FileId }
            where (versionId == null || s.VersionId == versionId) && (accountId == null || v.CreatedByAccountId == accountId)
                && v.VersionDisposition == "Current" && f.AvailabilityState == "Available" && f.InspectionEvidenceRef != null
                && !submissions.Any(x => x.CaseId == s.CaseId && x.RequestId == s.RequestId
                    && x.ItemId == s.ItemId && x.Sequence > s.Sequence)
                && reviews.Any(x => x.CaseId == s.CaseId && x.RequestId == s.RequestId && x.ItemId == s.ItemId
                    && x.DocumentId == s.DocumentId && x.VersionId == s.VersionId)
            select new ReviewedResponse(s.CaseId, s.RecipientPartyId, s.GrantId, v.CreatedByAccountId, s.VersionId))
            .ToArrayAsync(token);
    }
}
