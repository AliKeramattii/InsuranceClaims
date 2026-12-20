using System.Security.Cryptography;
using System.Text.Json;
using InsuranceClaims.Modules.Asm.Contracts;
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

internal static partial class DocumentRequestEndpoints
{
    internal static void MapAssignment(RouteGroupBuilder group)
    {
        group.MapGet("", AssignmentRequestsAsync).WithName("GetAssignmentDocumentRequests")
            .RequirePermission(TenantOperations.WorkOnAssignments);
        group.MapPost("", RequestForAssignmentAsync).WithName("CreateAssignmentDocumentRequest")
            .RequirePermission(TenantOperations.WorkOnAssignments);
    }

    private static Task<IResult> AssignmentRequestsAsync(Guid assignmentId, HttpContext http,
        IAssignmentAccess assignments, ICaseDirectory cases, DocDbContext database, ICurrentTenant tenant,
        IOperationLedger ledger, IAuditTrail audit, TimeProvider clock, CancellationToken token) =>
        AssignmentDocumentsAsync(assignmentId, null, http, assignments, cases, database, tenant, ledger, audit, clock, token);

    private static Task<IResult> RequestForAssignmentAsync(Guid assignmentId, DocumentRequestCreate body, HttpContext http,
        IAssignmentAccess assignments, ICaseDirectory cases, DocDbContext database, ICurrentTenant tenant,
        IOperationLedger ledger, IAuditTrail audit, TimeProvider clock, CancellationToken token) =>
        AssignmentDocumentsAsync(assignmentId, body, http, assignments, cases, database, tenant, ledger, audit, clock, token);

    private static async Task<IResult> AssignmentDocumentsAsync(Guid assignmentId, DocumentRequestCreate? body,
        HttpContext http, IAssignmentAccess assignments, ICaseDirectory cases, DocDbContext database, ICurrentTenant tenant,
        IOperationLedger ledger, IAuditTrail audit, TimeProvider clock, CancellationToken token)
    {
        var actor = Required(tenant);
        http.Response.Headers.CacheControl = "no-store";
        if (await assignments.FindActiveCaseAsync(assignmentId, actor.AccountId, token) is not { } caseId)
            return Unavailable();

        await using var transaction = await database.Database.BeginTransactionAsync(token);
        var shared = transaction.GetDbTransaction();
        if (await cases.LockAsync(caseId, shared, token) is not { State: Open, LossKind: "Financial" or "Both" }
            || await assignments.FindActiveCaseAsync(assignmentId, actor.AccountId, token, shared) != caseId)
            return Unavailable();

        var context = await cases.AssignmentContextAsync(caseId, clock.GetUtcNow(), shared, token);
        if (body is null)
        {
            var requests = await database.DocumentRequests.AsNoTracking()
                .Where(x => x.CaseId == caseId && x.SourceAssignmentId == assignmentId && x.CreatedByAccountId == actor.AccountId)
                .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.RequestId)
                .Select(x => new
                {
                    x.RequestId, x.CreatedAt, x.State,
                    Items = database.DocumentRequestItems.Where(i => i.CaseId == caseId && i.RequestId == x.RequestId)
                        .OrderBy(i => i.Position).Select(i => new
                        {
                            i.Description,
                            Responded = database.DocumentRequestSubmissions.Any(s => s.CaseId == caseId
                                && s.RequestId == x.RequestId && s.ItemId == i.ItemId),
                        }).ToArray(),
                }).ToListAsync(token);
            await audit.AppendAsync(shared, new AuditEffect("Assignment.Documents.Read", actor.AccountId,
                actor.TenantId, actor.OrganizationId, "Assignment", assignmentId) { AuditKind = "SensitiveAccess" }, token);
            await transaction.CommitAsync(token);
            return Results.Ok(new { context.Recipients, context.Policies, requests });
        }

        if (http.Request.Headers[IdempotencyKeyHeader] is not [{ } key] || key.Length is < 8 or > 128
            || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            return new ApiProblem(400, "idempotency_key_required");
        var errors = Validate(body);
        if (errors.Count != 0) return ApiProblem.InvalidFields(errors);
        DocumentRequestItemInput[] wanted = [.. body.Items!.Select(x => x!)];
        if (wanted.Any(x => x.IsRequired != null || x.Category != null
            || !context.Recipients.Any(r => r.PartyId == x.RecipientPartyId)))
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["items"] = ["Select a current recipient."] });

        var scope = new IdempotencyScope("Assignment.Documents.Create", ContractVersion, actor, $"assignment:{assignmentId:N}", key);
        byte[] fingerprint = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(wanted));
        if (await ledger.FindReceiptAsync(scope, token) is { } stored)
        {
            if (!CryptographicOperations.FixedTimeEquals(stored.Fingerprint, fingerprint))
                return new ApiProblem(409, "idempotency_conflict");
            http.Response.Headers[ReplayedHeader] = "true";
            return Receipt(stored.EffectId, stored.EffectVersion);
        }

        DocumentRequest request = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = Guid.NewGuid(), SourceAssignmentId = assignmentId,
            State = Open, CreatedAt = clock.GetUtcNow(), CreatedByAccountId = actor.AccountId,
        };
        database.DocumentRequests.Add(request);
        database.DocumentRequestItems.AddRange(BuildItems(request, wanted));
        await database.SaveChangesAsync(token);
        await RecordEffectAsync(shared, request, scope.OperationCode, "DocumentRequest.Created", actor, audit, ledger, token);
        if (!await ledger.TryRecordReceiptAsync(shared, scope,
            new(fingerprint, ResourceKind, request.RequestId, VersionOf(request)), token))
            return new ApiProblem(409, "operation_in_progress");
        await transaction.CommitAsync(token);
        return Receipt(request.RequestId, VersionOf(request));

        IResult Receipt(Guid requestId, string version)
        {
            SetETag(http, version);
            return Results.Created($"/api/assignments/{assignmentId}/document-requests", new { requestId });
        }
    }
}
