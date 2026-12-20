using System.Buffers.Binary;
using System.Buffers.Text;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Doc.Api;

/// <summary>
/// Requests for documents or information on a case. Open essential or unclassified items block
/// closure. Every change is committed with its audit record and outbox event.
/// Contract: wwwroot/openapi/cases.json in the host.
/// </summary>
internal static partial class DocumentRequestEndpoints
{
    internal const int ListLimit = 100;
    internal const int MaxItems = 20;
    internal const string CreateAction = "DocumentRequest.Create";
    internal const string CancelAction = "DocumentRequest.Cancel";

    private const string ResourceKind = "DocumentRequest";
    private const string Open = "Open";
    private const string Cancelled = "Cancelled";
    private const int ContractVersion = 1;
    private const string IdempotencyKeyHeader = "Idempotency-Key";
    private const string ReplayedHeader = "Idempotency-Replayed";

    internal static void Map(RouteGroupBuilder requests)
    {
        requests.MapGet("", ListAsync)
            .WithName("ListDocumentRequests")
            .RequirePermission(TenantOperations.ReadDocumentRequests);
        requests.MapPost("", CreateAsync)
            .WithName("CreateDocumentRequest")
            .RequirePermission(TenantOperations.ManageDocumentRequests);
        requests.MapGet("{requestId:guid}", GetAsync)
            .WithName("GetDocumentRequest")
            .RequirePermission(TenantOperations.ReadDocumentRequests);
        requests.MapPost("{requestId:guid}/cancel", CancelAsync)
            .WithName("CancelDocumentRequest")
            .RequirePermission(TenantOperations.ManageDocumentRequests);
        requests.MapGet("{requestId:guid}/items/{itemId:guid}/reviews", ListItemReviewsAsync)
            .WithName("ListDocumentRequestItemReviews")
            .RequirePermission(TenantOperations.ReadDocumentRequests);
        requests.MapPost("{requestId:guid}/items/{itemId:guid}/reviews", ReviewItemAsync)
            .WithName("ReviewDocumentRequestItem")
            .RequirePermission(TenantOperations.ReadDocumentRequests)
            .RequirePermission(TenantOperations.ReviewDocumentRequestItems);
    }

    private static async Task<IResult> ListAsync(
        Guid caseId, int? offset, int? limit, HttpContext http, ICaseDirectory cases, DocDbContext database,
        CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = [];
        if (offset is < 0)
        {
            errors["offset"] = ["Must be zero or greater."];
        }

        if (limit is < 1 or > ListLimit)
        {
            errors["limit"] = [$"Must be between 1 and {ListLimit}."];
        }

        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        if (await cases.FindAsync(caseId, cancellationToken) is null)
        {
            return Unavailable();
        }

        int start = offset ?? 0;
        int size = limit ?? ListLimit;
        List<DocumentRequest> requests = await database.DocumentRequests.AsNoTracking()
            .Where(x => x.CaseId == caseId)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.RequestId)
            .Skip(start)
            .Take(size + 1)
            .ToListAsync(cancellationToken);
        int? nextOffset = null;
        if (requests.Count > size)
        {
            requests.RemoveAt(size);
            nextOffset = start <= int.MaxValue - size ? start + size : null;
        }

        Guid[] ids = [.. requests.Select(x => x.RequestId)];
        ILookup<Guid, DocumentRequestItem> items = (await database.DocumentRequestItems.AsNoTracking()
            .Where(x => x.CaseId == caseId && ids.Contains(x.RequestId))
            .ToListAsync(cancellationToken))
            .ToLookup(x => x.RequestId);

        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new DocumentRequestListResponse(
            [.. requests.Select(x => ToResponse(x, items[x.RequestId]))], nextOffset));
    }

    private static async Task<IResult> GetAsync(
        Guid caseId, Guid requestId, HttpContext http, DocDbContext database, CancellationToken cancellationToken)
    {
        DocumentRequest? request = await database.DocumentRequests.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        if (request is null)
        {
            return Unavailable();
        }

        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(request));
        return Results.Ok(ToResponse(request, await ItemsOfAsync(database, caseId, requestId, cancellationToken)));
    }

    private static async Task<IResult> CreateAsync(
        Guid caseId,
        DocumentRequestCreate body,
        HttpContext http,
        ICaseDirectory cases,
        DocDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (http.Request.Headers[IdempotencyKeyHeader] is not [{ } key])
        {
            return new ApiProblem(StatusCodes.Status400BadRequest, "idempotency_key_required");
        }

        Dictionary<string, string[]> errors = Validate(body);
        if (key.Length is < 8 or > 128 || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            errors[IdempotencyKeyHeader] = ["Must be 8 to 128 ASCII letters, digits, hyphens or underscores."];
        }

        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        if (await cases.FindAsync(caseId, cancellationToken) is not { } target)
        {
            return Unavailable();
        }

        TenantContext actor = Required(tenant);
        IdempotencyScope scope = new(CreateAction, ContractVersion, actor, $"case:{caseId:N}", key);
        DocumentRequestItemInput[] wanted = [.. body.Items!.Select(x => x!)];
        byte[] fingerprint = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(wanted));

        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } stored)
        {
            return await ReplayAsync(stored, fingerprint, caseId, http, database, cancellationToken);
        }

        if (!target.AcceptsDocuments)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "case_not_accepting_documents");
        }

        Guid[] recipients =
            [.. wanted.Where(x => x.RecipientPartyId is not null).Select(x => x.RecipientPartyId!.Value)];
        if (!await cases.AreAllPartiesAsync(caseId, recipients, cancellationToken))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["items"] = ["recipientPartyId must be a party of this case."],
            });
        }

        DocumentRequest request = new()
        {
            OwnerTenantId = actor.TenantId,
            CaseId = caseId,
            RequestId = Guid.NewGuid(),
            State = Open,
            CreatedAt = clock.GetUtcNow(),
            CreatedByAccountId = actor.AccountId,
        };
        List<DocumentRequestItem> items = BuildItems(request, wanted);

        await using (IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken))
        {
            DbTransaction shared = transaction.GetDbTransaction();
            CaseStatus? locked = await cases.LockAsync(caseId, shared, cancellationToken);
            if (locked is null)
            {
                return Unavailable();
            }
            if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } concurrentReceipt)
            {
                return await ReplayAsync(concurrentReceipt, fingerprint, caseId, http, database, cancellationToken);
            }
            if (!locked.AcceptsDocuments)
            {
                return new ApiProblem(StatusCodes.Status409Conflict, "case_not_accepting_documents");
            }

            database.DocumentRequests.Add(request);
            database.DocumentRequestItems.AddRange(items);
            await database.SaveChangesAsync(cancellationToken);
            await RecordEffectAsync(
                shared, request, CreateAction, "DocumentRequest.Created", actor, audit, ledger, cancellationToken);
            IdempotencyReceipt receipt = new(fingerprint, ResourceKind, request.RequestId, VersionOf(request));
            if (await ledger.TryRecordReceiptAsync(shared, scope, receipt, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return Created(http, caseId, ToResponse(request, items), VersionOf(request));
            }

            await transaction.RollbackAsync(cancellationToken);
        }

        database.ChangeTracker.Clear();
        return await ledger.FindReceiptAsync(scope, cancellationToken) is { } winner
            ? await ReplayAsync(winner, fingerprint, caseId, http, database, cancellationToken)
            : new ApiProblem(StatusCodes.Status409Conflict, "operation_in_progress");
    }

    private static List<DocumentRequestItem> BuildItems(DocumentRequest request, DocumentRequestItemInput[] wanted) =>
        [
            .. wanted.Select((x, index) => new DocumentRequestItem
            {
                OwnerTenantId = request.OwnerTenantId,
                CaseId = request.CaseId,
                RequestId = request.RequestId,
                ItemId = Guid.NewGuid(),
                Position = index + 1,
                Description = x.Description!.Trim(),
                Category = x.Category,
                RecipientPartyId = x.RecipientPartyId,
                IsRequired = x.IsRequired,
            }),
        ];

    /// <summary>The answer of the original creation, also if the request was cancelled since.</summary>
    private static async Task<IResult> ReplayAsync(
        IdempotencyReceipt receipt,
        byte[] fingerprint,
        Guid caseId,
        HttpContext http,
        DocDbContext database,
        CancellationToken cancellationToken)
    {
        if (!CryptographicOperations.FixedTimeEquals(receipt.Fingerprint, fingerprint))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "idempotency_conflict");
        }

        DocumentRequest? request = await database.DocumentRequests.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == receipt.EffectId, cancellationToken);
        if (request is null)
        {
            return Unavailable();
        }

        request.State = Open;
        request.CancelledAt = null;
        request.CancellationReason = null;
        http.Response.Headers[ReplayedHeader] = "true";
        return Created(
            http, caseId,
            ToResponse(request, await ItemsOfAsync(database, caseId, request.RequestId, cancellationToken)),
            receipt.EffectVersion);
    }

    /// <summary>Needs If-Match with the ETag of the request, and a reason. The request is kept.</summary>
    private static async Task<IResult> CancelAsync(
        Guid caseId,
        Guid requestId,
        ReasonRequest body,
        HttpContext http,
        ICaseDirectory cases,
        DocDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (!IsText(body.Reason, 500))
        {
            return ApiProblem.InvalidFields(
                new Dictionary<string, string[]> { ["reason"] = ["Required, 1 to 500 characters."] });
        }

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        DbTransaction shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
        if (parent is null)
        {
            return Unavailable();
        }
        DocumentRequest? request = await database.DocumentRequests
            .SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        if (request is null)
        {
            return Unavailable();
        }

        if (RequireVersion(http, request) is { } refusal)
        {
            return refusal;
        }

        if (request.State != Open)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "document_request_not_open");
        }
        if (!parent.AcceptsDocuments)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "case_not_accepting_documents");
        }
        List<DocumentRequestItem> items = await ItemsOfAsync(database, caseId, requestId, cancellationToken);
        if (items.Any(item => item.IsRequired != false))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "required_document_disposition_required");
        }

        TenantContext actor = Required(tenant);
        request.State = Cancelled;
        request.CancelledAt = clock.GetUtcNow();
        request.CancelledByAccountId = actor.AccountId;
        request.CancellationReason = body.Reason!.Trim();

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed);
        }

        await RecordEffectAsync(
            shared, request, CancelAction, "DocumentRequest.Cancelled", actor, audit,
            ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        SetETag(http, VersionOf(request));
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(ToResponse(request, items));
    }

    internal static Dictionary<string, string[]> Validate(DocumentRequestCreate body)
    {
        Dictionary<string, string[]> errors = [];
        if (body.Items is not { Count: > 0 and <= MaxItems } items || items.Any(x => x is null))
        {
            errors["items"] = [$"1 to {MaxItems} items."];
        }
        else if (items.Any(x => !IsText(x!.Description, 500)))
        {
            errors["items"] = ["Each item needs a description of 1 to 500 characters."];
        }
        else if (items.Any(x => x!.Category is { } category
            && (category.Length is 0 or > 64 || !category.All(char.IsAsciiLetterOrDigit))))
        {
            errors["items"] = ["category must be 1 to 64 ASCII letters or digits."];
        }

        return errors;
    }

    /// <summary>Line breaks are text; other control characters are not.</summary>
    private static bool IsText(string? value, int maximum) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= maximum
        && !value.Any(c => char.IsControl(c) && c is not ('\r' or '\n'));

    private static async Task<List<DocumentRequestItem>> ItemsOfAsync(
        DocDbContext database, Guid caseId, Guid requestId, CancellationToken cancellationToken) =>
        await database.DocumentRequestItems.AsNoTracking()
            .Where(x => x.CaseId == caseId && x.RequestId == requestId)
            .ToListAsync(cancellationToken);

    private static async Task RecordEffectAsync(
        DbTransaction transaction,
        DocumentRequest request,
        string action,
        string eventType,
        TenantContext actor,
        IAuditTrail audit,
        IOperationLedger ledger,
        CancellationToken cancellationToken)
    {
        await audit.AppendAsync(
            transaction,
            new AuditEffect(
                action, actor.AccountId, request.OwnerTenantId, actor.OrganizationId, ResourceKind,
                request.RequestId)
            {
                ResourceVersion = VersionOf(request),
            },
            cancellationToken);
        await ledger.EnqueueAsync(
            transaction,
            new OutboxMessage(
                request.OwnerTenantId, ResourceKind, request.RequestId,
                BinaryPrimitives.ReadInt64BigEndian(request.RowVersion), eventType),
            cancellationToken);
    }

    private static DocumentRequestResponse ToResponse(
        DocumentRequest request, IEnumerable<DocumentRequestItem> items) => new(
        request.RequestId,
        request.State,
        request.CreatedAt,
        request.CreatedByAccountId,
        request.CancelledAt,
        request.CancellationReason,
        [.. items.OrderBy(x => x.Position).Select(x => new DocumentRequestItemResponse(
            x.ItemId, x.Description, x.Category, x.RecipientPartyId, x.IsRequired))]);

    private static TenantContext Required(ICurrentTenant tenant) =>
        tenant.Context ?? throw new InvalidOperationException("The endpoint ran without a tenant context.");

    private static string VersionOf(DocumentRequest request) => Base64Url.EncodeToString(request.RowVersion);

    private static string Quoted(string version) => $"\"{version}\"";

    private static void SetETag(HttpContext http, string version) => http.Response.Headers.ETag = Quoted(version);

    private static ApiProblem? RequireVersion(HttpContext http, DocumentRequest request)
    {
        var ifMatch = http.Request.Headers.IfMatch;
        if (ifMatch.Count == 0)
        {
            return new ApiProblem(StatusCodes.Status428PreconditionRequired);
        }
        return ifMatch is [{ } version] && string.Equals(version, Quoted(VersionOf(request)), StringComparison.Ordinal)
            ? null : new ApiProblem(StatusCodes.Status412PreconditionFailed);
    }

    private static IResult Created(HttpContext http, Guid caseId, DocumentRequestResponse body, string version)
    {
        SetETag(http, version);
        return Results.Created($"/api/cases/{caseId}/document-requests/{body.RequestId}", body);
    }

    private static ApiProblem Unavailable() => new(StatusCodes.Status404NotFound);
}

internal sealed record DocumentRequestItemInput(string? Description, string? Category, Guid? RecipientPartyId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? IsRequired = null);

internal sealed record DocumentRequestCreate(IReadOnlyList<DocumentRequestItemInput?>? Items);

internal sealed record ReasonRequest(string? Reason);

internal sealed record DocumentRequestItemResponse(
    Guid ItemId, string Description, string? Category, Guid? RecipientPartyId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? IsRequired);

internal sealed record DocumentRequestResponse(
    Guid RequestId,
    string State,
    DateTimeOffset CreatedAt,
    Guid CreatedByAccountId,
    DateTimeOffset? CancelledAt,
    string? CancellationReason,
    IReadOnlyList<DocumentRequestItemResponse> Items);

internal sealed record DocumentRequestListResponse(
    IReadOnlyList<DocumentRequestResponse> Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? NextOffset);
