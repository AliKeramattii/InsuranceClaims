using System.Data;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Doc.Api;

internal static partial class DocumentRequestEndpoints
{
    private static async Task<IResult> ListItemReviewsAsync(Guid caseId, Guid requestId, Guid itemId, int? offset,
        HttpContext http, DocDbContext database, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken token)
    {
        int skip = offset ?? 0;
        if (skip < 0 || skip > int.MaxValue - ListLimit)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["offset"] = ["Invalid offset."] });
        }
        if (!await database.DocumentRequestItems.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId && x.ItemId == itemId, token))
        {
            return Unavailable();
        }

        var records = await database.DocumentRequestItemReviews
            .Where(x => x.CaseId == caseId && x.RequestId == requestId && x.ItemId == itemId)
            .OrderBy(x => x.Sequence).Skip(skip).Take(ListLimit + 1).ToListAsync(token);
        var submission = await SubmissionViews(database, caseId, requestId)
            .SingleOrDefaultAsync(row => row.Submission.ItemId == itemId, token);
        TenantContext actor = Required(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect("DocumentRequest.ReadItemReview", actor.AccountId, actor.TenantId,
            actor.OrganizationId, "DocumentRequestItem", itemId) { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new
        {
            items = records.Take(ListLimit).Select(ItemReviewDetail),
            nextOffset = records.Count > ListLimit ? (int?)(skip + ListLimit) : null,
            latestPersonalResponse = submission is null ? null : new
            {
                submission.Submission.DocumentId, submission.Submission.VersionId,
                submission.Submission.SubmittedAt, responseState = submission.State,
            },
        });
    }

    private static async Task<IResult> ReviewItemAsync(Guid caseId, Guid requestId, Guid itemId, DocumentItemReviewInput body,
        HttpContext http, DocDbContext database, ICaseDirectory cases, ICaseDocumentVersions documents, ICurrentTenant tenant,
        IAuditTrail audit, IOperationLedger ledger, TimeProvider clock, CancellationToken token)
    {
        if (body.Outcome is not ("Accepted" or "CorrectionRequired" or "Rejected") || !IsText(body.Reason, 500)
            || body.DocumentId == Guid.Empty || body.VersionId == Guid.Empty)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["review"] = ["A supported review outcome, reason and exact document version are required."],
            });
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, token);
        var request = await database.DocumentRequests.SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, token);
        var item = await database.DocumentRequestItems.SingleOrDefaultAsync(
            x => x.CaseId == caseId && x.RequestId == requestId && x.ItemId == itemId, token);
        if (parent is null || request is null || item is null)
        {
            return Unavailable();
        }
        if (RequireVersion(http, request) is { } refusal)
        {
            return refusal;
        }
        if (request.State != Open || !parent.AcceptsDocuments)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "document_request_not_open");
        }

        TenantContext actor = Required(tenant);
        if (item.RecipientPartyId is not { } recipient
            || http.RequestServices.GetService<IDocumentRequestReviewEvidence>() is not { } evidence
            || !await IsReviewDocumentAvailableAsync(database, documents, caseId, requestId, itemId, recipient,
                body.DocumentId, body.VersionId, token)
            || !await evidence.IsVerifiedAsync(actor, caseId, requestId, itemId, recipient, body.DocumentId, body.VersionId,
                body.Outcome, shared, token))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "document_response_evidence_unavailable");
        }

        var previous = await database.DocumentRequestItemReviews
            .Where(x => x.CaseId == caseId && x.RequestId == requestId && x.ItemId == itemId)
            .OrderByDescending(x => x.Sequence).FirstOrDefaultAsync(token);
        if (previous is not null && previous.DocumentId == body.DocumentId && previous.VersionId == body.VersionId
            && previous.Outcome == body.Outcome)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "document_response_already_reviewed");
        }
        DocumentRequestItemReview result = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, ItemId = itemId,
            Sequence = (previous?.Sequence ?? 0) + 1, DocumentId = body.DocumentId, VersionId = body.VersionId,
            Outcome = body.Outcome, Reason = body.Reason!.Trim(), ReviewedAt = clock.GetUtcNow(), ReviewedByAccountId = actor.AccountId,
        };
        database.DocumentRequestItemReviews.Add(result);
        database.Entry(request).Property(x => x.State).IsModified = true;
        try
        {
            await database.SaveChangesAsync(token);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed);
        }

        await RecordEffectAsync(shared, request, TenantOperations.ReviewDocumentRequestItems.Code,
            "DocumentRequest.ItemReviewed", actor, audit, ledger, token);
        // The aggregate event cannot distinguish submitters on a multi-recipient request.
        if (await database.DocumentRequestSubmissions.AnyAsync(s => s.CaseId == caseId && s.RequestId == requestId
            && s.ItemId == itemId && s.DocumentId == body.DocumentId && s.VersionId == body.VersionId, token))
            await ledger.EnqueueAsync(shared, new OutboxMessage(actor.TenantId, "DocumentResponse", body.VersionId,
                System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(request.RowVersion), "DocumentResponse.Reviewed"), token);
        await transaction.CommitAsync(token);
        SetETag(http, VersionOf(request));
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(ItemReviewDetail(result));
    }

    private static async Task<bool> IsReviewDocumentAvailableAsync(DocDbContext database, ICaseDocumentVersions documents,
        Guid caseId, Guid requestId, Guid itemId, Guid recipient, Guid documentId, Guid versionId, CancellationToken token)
    {
        bool personal = await database.Documents.AnyAsync(x => x.CaseId == caseId && x.DocumentId == documentId
            && x.DocumentCategory == DocumentRequestSubmission.DocumentCategory, token);
        return personal
            ? await SubmissionViews(database, caseId, requestId).AnyAsync(row => row.Submission.ItemId == itemId
                && row.Submission.RecipientPartyId == recipient && row.Submission.DocumentId == documentId
                && row.Submission.VersionId == versionId && row.VersionDisposition == "Current"
                && row.FileState == "Available" && row.InspectionEvidence != null, token)
            : await documents.IsAvailableAsync(caseId, documentId, versionId, token);
    }

    private static object ItemReviewDetail(DocumentRequestItemReview review) => new
    {
        review.Sequence, review.DocumentId, review.VersionId, review.Outcome, review.Reason, review.ReviewedAt, review.ReviewedByAccountId,
    };
}

internal sealed record DocumentItemReviewInput(string? Outcome, string? Reason, Guid DocumentId, Guid VersionId);
