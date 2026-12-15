using System.Buffers.Binary;
using System.Data;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace InsuranceClaims.Modules.Doc.Api;

internal static partial class DocumentRequestEndpoints
{
    internal const string SubmitPersonalResponse = "DocumentRequest.SubmitPersonalResponse";
    private const string SubmittedEvent = "DocumentRequest.ResponseSubmitted";

    internal static void MapPersonal(RouteGroupBuilder requests)
    {
        requests.MapGet("", ListPersonalAsync).WithName("ListPersonalDocumentRequests")
            .RequireAuthorization(AccessPolicies.Personal);
        requests.MapGet("{requestId:guid}", GetPersonalAsync).WithName("GetPersonalDocumentRequest")
            .RequireAuthorization(AccessPolicies.Personal);
        requests.MapPost("{requestId:guid}/items/{itemId:guid}/responses", SubmitPersonalAsync)
            .WithName("SubmitPersonalDocumentResponse").RequireAuthorization(AccessPolicies.Personal)
            .WithMetadata(new RequiresSessionMetadata());
    }

    private static async Task<IResult> ListPersonalAsync(Guid caseId, int? offset, HttpContext http,
        DbContextOptions<DocDbContext> options, IPersonalCaseAccess access, IDisclosureAudit audit, CancellationToken token)
    {
        if (PersonalSessionScope.From(http) is not { } scope)
        {
            return new ApiProblem(StatusCodes.Status401Unauthorized);
        }
        if (offset is < 0 or > int.MaxValue - ListLimit)
        {
            return new ApiProblem(StatusCodes.Status400BadRequest);
        }

        await using DocDbContext database = new(options, scope);
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        if (await access.LockAsync(scope, caseId, transaction.GetDbTransaction(), token) is not { } authority)
        {
            return Unavailable();
        }
        int start = offset ?? 0;
        var addressed = AddressedItems(database, caseId, authority);
        var items = await database.DocumentRequests.AsNoTracking()
            .Where(request => request.CaseId == caseId && addressed.Any(item => item.RequestId == request.RequestId))
            .OrderByDescending(request => request.CreatedAt).ThenBy(request => request.RequestId)
            .Select(request => new PersonalDocumentRequestSummary(request.RequestId, request.State, request.CreatedAt))
            .Skip(start).Take(ListLimit + 1).ToListAsync(token);
        await transaction.CommitAsync(token);
        await AuditPersonalReadAsync(audit, scope, "DocumentRequest.ListPersonal", "Case", caseId, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items = items.Take(ListLimit), nextOffset = items.Count > ListLimit ? (int?)(start + ListLimit) : null });
    }

    private static async Task<IResult> GetPersonalAsync(Guid caseId, Guid requestId, HttpContext http,
        DbContextOptions<DocDbContext> options, IPersonalCaseAccess access, IDisclosureAudit audit, CancellationToken token)
    {
        if (PersonalSessionScope.From(http) is not { } scope)
        {
            return new ApiProblem(StatusCodes.Status401Unauthorized);
        }
        await using DocDbContext database = new(options, scope);
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        if (await access.LockAsync(scope, caseId, transaction.GetDbTransaction(), token) is not { } authority)
        {
            return Unavailable();
        }
        var addressed = AddressedItems(database, caseId, authority).Where(item => item.RequestId == requestId);
        var request = await database.DocumentRequests.AsNoTracking().SingleOrDefaultAsync(x =>
            x.CaseId == caseId && x.RequestId == requestId && addressed.Any(), token);
        if (request is null)
        {
            return Unavailable();
        }

        var items = await addressed.OrderBy(item => item.Position).ToListAsync(token);
        Guid[] itemIds = [.. items.Select(item => item.ItemId)];
        var responses = await SubmissionViews(database, caseId, requestId)
            .Where(row => itemIds.Contains(row.Submission.ItemId) && row.AccountId == scope.AccountId)
            .ToDictionaryAsync(row => row.Submission.ItemId, token);
        await transaction.CommitAsync(token);
        await AuditPersonalReadAsync(audit, scope, "DocumentRequest.ReadPersonal", ResourceKind, requestId, token);
        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(request));
        return Results.Ok(new
        {
            request.RequestId, request.State, request.CreatedAt,
            items = items.Select(item => new
            {
                item.ItemId, item.Description, item.Category, item.IsRequired,
                responseState = responses.TryGetValue(item.ItemId, out var response) ? response.State : "AwaitingResponse",
                submittedAt = response?.Submission.SubmittedAt,
            }),
        });
    }

    private static async Task<IResult> SubmitPersonalAsync(Guid caseId, Guid requestId, Guid itemId, HttpContext http,
        DbContextOptions<DocDbContext> options, IPersonalCaseAccess access, IPrivateFileStore store, IFileScanner scanner,
        IAuditTrail audit, IOperationLedger ledger, IBrokerageActivity brokerage, TimeProvider clock, ILoggerFactory logs,
        CancellationToken token)
    {
        if (PersonalSessionScope.From(http) is not { } scope)
        {
            return new ApiProblem(StatusCodes.Status401Unauthorized);
        }
        await using DocDbContext database = new(options, scope);
        var authority = await access.FindAsync(scope, caseId, token);
        var (initial, refusal) = await SubmissionTargetAsync(database, authority, scope, caseId, requestId, itemId, http, false, token);
        if (initial is null)
        {
            return refusal!;
        }
        if (!await brokerage.IsActiveAsync(scope.TenantId, token))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "organization_inactive");
        }
        ILogger log = logs.CreateLogger(typeof(DocumentRequestEndpoints));
        var (upload, uploadRefusal) = await AttachmentEndpoints.StageUploadAsync(http, store, scanner, scope.TenantId,
            caseId, scope.AccountId, DocumentRequestSubmission.DocumentCategory, null, clock, log, token);
        if (upload is null)
        {
            return uploadRefusal!;
        }

        bool committed = false;
        DocumentRequestSubmission submission;
        DocumentRequest request;
        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
            var shared = transaction.GetDbTransaction();
            if (!await brokerage.LockActiveAsync(scope.TenantId, shared, token))
            {
                return new ApiProblem(StatusCodes.Status409Conflict, "organization_inactive");
            }
            var current = await access.LockAsync(scope, caseId, shared, token);
            var (target, currentRefusal) = await SubmissionTargetAsync(database, current, scope, caseId, requestId, itemId, http, true, token);
            if (target is null || target.GrantId != initial.GrantId)
            {
                return currentRefusal ?? Unavailable();
            }

            request = target.Request;
            submission = new()
            {
                OwnerTenantId = scope.TenantId, CaseId = caseId, RequestId = requestId, ItemId = itemId,
                Sequence = (target.Latest?.Submission.Sequence ?? 0) + 1, RecipientPartyId = target.Recipient,
                GrantId = target.GrantId, DocumentId = upload.Document.DocumentId, VersionId = upload.Version.VersionId,
                SubmittedAt = clock.GetUtcNow(),
            };
            await AttachmentEndpoints.PersistUploadAsync(database, upload, token);
            database.DocumentRequestSubmissions.Add(submission);
            database.Entry(request).Property(x => x.State).IsModified = true;
            await database.SaveChangesAsync(token);
            await audit.AppendAsync(shared, new AuditEffect(SubmitPersonalResponse, scope.AccountId, scope.TenantId,
                null, ResourceKind, requestId) { ResourceVersion = VersionOf(request) }, token);
            await ledger.EnqueueAsync(shared, new OutboxMessage(scope.TenantId, ResourceKind, requestId,
                BinaryPrimitives.ReadInt64BigEndian(request.RowVersion), SubmittedEvent), token);
            await transaction.CommitAsync(token);
            committed = true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed);
        }
        finally
        {
            if (!committed)
            {
                await store.DeleteAsync(upload.File.StorageRef, CancellationToken.None);
            }
        }

        await AttachmentEndpoints.ScanStoredAsync(database, audit, null, scanner, upload, log, token);
        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(request));
        return Results.Json(new
        {
            submission.ItemId, submission.SubmittedAt,
            responseState = SubmissionView.StateOf(upload.File.AvailabilityState, upload.File.InspectionEvidenceRef, null),
        }, statusCode: StatusCodes.Status201Created);
    }

    private static IQueryable<DocumentRequestItem> AddressedItems(DocDbContext database, Guid caseId, PersonalCaseAuthority authority)
    {
        Guid[] parties = [.. authority.PartyGrants.Keys];
        return database.DocumentRequestItems.AsNoTracking()
            .Where(item => item.CaseId == caseId && item.RecipientPartyId != null && parties.Contains(item.RecipientPartyId.Value));
    }

    private static async Task<(PersonalSubmissionTarget? Target, IResult? Refusal)> SubmissionTargetAsync(
        DocDbContext database, PersonalCaseAuthority? authority, PersonalSessionScope scope, Guid caseId, Guid requestId, Guid itemId, HttpContext http,
        bool track, CancellationToken token)
    {
        if (authority is null)
        {
            return (null, Unavailable());
        }
        Guid? recipient = await AddressedItems(database, caseId, authority)
            .Where(item => item.RequestId == requestId && item.ItemId == itemId).Select(item => item.RecipientPartyId)
            .SingleOrDefaultAsync(token);
        if (recipient is not Guid party || !authority.PartyGrants.TryGetValue(party, out Guid grantId))
        {
            return (null, Unavailable());
        }
        var requests = track ? database.DocumentRequests.AsTracking() : database.DocumentRequests.AsNoTracking();
        var request = await requests.SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, token);
        if (request is null)
        {
            return (null, Unavailable());
        }
        if (RequireVersion(http, request) is { } refusal)
        {
            return (null, refusal);
        }
        if (request.State != Open || authority.State != "Open")
        {
            return (null, new ApiProblem(StatusCodes.Status409Conflict, "document_request_not_open"));
        }
        var latest = await SubmissionViews(database, caseId, requestId)
            .SingleOrDefaultAsync(row => row.Submission.ItemId == itemId, token);
        string? lastReview = await database.DocumentRequestItemReviews.AsNoTracking()
            .Where(row => row.CaseId == caseId && row.RequestId == requestId && row.ItemId == itemId)
            .OrderByDescending(row => row.Sequence).Select(row => row.Outcome).FirstOrDefaultAsync(token);
        if (lastReview == "Accepted" || (latest?.AccountId == scope.AccountId && latest.State == "Submitted"))
        {
            return (null, new ApiProblem(StatusCodes.Status409Conflict, "document_response_not_open"));
        }
        return (new(request, party, grantId, latest), null);
    }

    internal static IQueryable<SubmissionView> SubmissionViews(DocDbContext database, Guid caseId, Guid requestId) =>
        from submission in database.DocumentRequestSubmissions.AsNoTracking()
        where submission.CaseId == caseId && submission.RequestId == requestId
            && !database.DocumentRequestSubmissions.Any(later => later.CaseId == caseId && later.RequestId == requestId
                && later.ItemId == submission.ItemId && later.Sequence > submission.Sequence)
        join version in database.DocumentVersions.AsNoTracking()
            on new { submission.OwnerTenantId, submission.CaseId, submission.DocumentId, submission.VersionId }
            equals new { version.OwnerTenantId, version.CaseId, version.DocumentId, version.VersionId }
        join file in database.FileObjects.AsNoTracking()
            on new { version.OwnerTenantId, version.CaseId, version.FileId } equals new { file.OwnerTenantId, file.CaseId, file.FileId }
        let outcome = database.DocumentRequestItemReviews.Where(review => review.CaseId == caseId
                && review.RequestId == requestId && review.ItemId == submission.ItemId
                && review.DocumentId == submission.DocumentId && review.VersionId == submission.VersionId)
            .OrderByDescending(review => review.Sequence).Select(review => review.Outcome).FirstOrDefault()
        select new SubmissionView
        {
            Submission = submission, AccountId = version.CreatedByAccountId,
            FileState = file.AvailabilityState, InspectionEvidence = file.InspectionEvidenceRef, Outcome = outcome,
            VersionDisposition = version.VersionDisposition,
        };

    private static Task AuditPersonalReadAsync(IDisclosureAudit audit, PersonalSessionScope scope, string action,
        string resource, Guid id, CancellationToken token) =>
        audit.RecordDisclosureAsync(new AuditEffect(action, scope.AccountId, scope.TenantId, null, resource, id)
        {
            AuditKind = "SensitiveAccess",
        }, token);

    private sealed record PersonalDocumentRequestSummary(Guid RequestId, string State, DateTimeOffset CreatedAt);

    private sealed record PersonalSubmissionTarget(DocumentRequest Request, Guid Recipient, Guid GrantId, SubmissionView? Latest);

    internal sealed class SubmissionView
    {
        public required DocumentRequestSubmission Submission { get; init; }
        public Guid AccountId { get; init; }
        public required string FileState { get; init; }
        public string? InspectionEvidence { get; init; }
        public string? Outcome { get; init; }
        public required string VersionDisposition { get; init; }
        public string State => StateOf(FileState, InspectionEvidence, Outcome);

        public static string StateOf(string fileState, string? evidence, string? outcome) =>
            fileState == "Available" && evidence is not null ? outcome ?? "Submitted" : "Quarantined";
    }
}
