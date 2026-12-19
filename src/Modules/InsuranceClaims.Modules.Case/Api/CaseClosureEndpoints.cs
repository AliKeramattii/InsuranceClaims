using System.Data;
using System.Text.Json;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Case.Api;

internal static partial class CaseEndpoints
{
    private static async Task<IResult> CloseAsync(Guid caseId, CloseCaseInput body, HttpContext http, CaseDbContext database,
        ICaseDirectory cases, IEnumerable<ICaseClosureCheck> checks, ICurrentTenant tenant, IAuditTrail audit,
        ICaseClosureFinancialSnapshot financialSnapshot, IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        string? reason = body.Reason?.Trim();
        if (reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl)
            || body.EvidenceDocumentId == Guid.Empty || body.EvidenceVersionId == Guid.Empty)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["closure"] = ["A reason of up to 500 characters and an exact evidence document version are required."],
            });
        }

        string operation = TenantOperations.CloseCases.Code;
        if (http.RequestServices.GetService<IFreshMfaEvidence>() is not { } mfa
            || !await mfa.IsValidAsync(http, operation, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var shared = transaction.GetDbTransaction();
        if (await cases.LockAsync(caseId, shared, cancellationToken) is null)
        {
            return Unavailable();
        }
        CaseRecord? record = await database.CaseRecords.SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (Precondition(record, http) is { } refusal)
        {
            return refusal;
        }
        if (record!.State != Open)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "case_not_open");
        }

        foreach (var check in checks)
        {
            if ((await check.ListBlockersAsync(caseId, cancellationToken, shared)).Count != 0)
            {
                return new ApiProblem(StatusCodes.Status409Conflict, "case_closure_blocked");
            }
        }

        TenantContext actor = Required(tenant);
        if (http.RequestServices.GetService<ICaseClosureEvidence>() is not { } evidence
            || !await evidence.IsVerifiedAsync(actor, caseId, VersionOf(record), body.EvidenceDocumentId,
                body.EvidenceVersionId, shared, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "closure_evidence_unavailable");
        }

        CaseClosureFinancialSnapshot snapshot = await financialSnapshot.ReadAsync(caseId, shared, cancellationToken);
        record.State = "Closed";
        database.CaseHistory.Add(new CaseHistory
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, ChangeId = Guid.NewGuid(), ChangeKind = "CaseClosed",
            BeforeState = Open, AfterState = "Closed", DecisionReason = reason, ActorAccountId = actor.AccountId,
            ActingOrganizationId = actor.OrganizationId, OccurredAt = clock.GetUtcNow(),
            BeforeAfterFacts = JsonSerializer.Serialize(new
            {
                body.EvidenceDocumentId, body.EvidenceVersionId, CaseVersion = VersionOf(record), snapshot.Claims, snapshot.Payments,
            }),
        });
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        await RecordEffectAsync(shared, record, operation, "Case.Closed", actor, audit, ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetETag(http, VersionOf(record));
        return Results.NoContent();
    }

    private static async Task<IResult> GetClosureReadinessAsync(Guid caseId, HttpContext http, CaseDbContext database, ICaseDirectory cases,
        IEnumerable<ICaseClosureCheck> checks, ICurrentTenant tenant, IDisclosureAudit audit,
        IAuthorizationService authorization, CancellationToken cancellationToken)
    {
        List<string> blockers = [];
        await using (var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken))
        {
            var shared = transaction.GetDbTransaction();
            CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
            if (parent is null)
            {
                return Unavailable();
            }
            if (parent.State != Open)
            {
                blockers.Add("case_not_open");
            }
            foreach (ICaseClosureCheck check in checks)
            {
                blockers.AddRange(await check.ListBlockersAsync(caseId, cancellationToken, shared));
            }
            await transaction.CommitAsync(cancellationToken);
        }

        if (http.RequestServices.GetService<ICaseClosureEvidence>() is null)
        {
            blockers.Add("closure_evidence_unavailable");
        }
        TenantContext actor = Required(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect("Case.ReadClosureReadiness", actor.AccountId,
            actor.TenantId, actor.OrganizationId, ResourceKind, caseId)
        {
            AuditKind = "SensitiveAccess",
        }, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        async Task<bool> AllowsAsync(TenantOperation operation) =>
            (await authorization.AuthorizeAsync(http.User, http, new TenantPermissionRequirement(operation))).Succeeded;

        return Results.Ok(new
        {
            blockers,
            canClose = await AllowsAsync(TenantOperations.CloseCases),
            canReopen = await AllowsAsync(TenantOperations.ReopenCases),
        });
    }

    private static async Task<IResult> GetClosureHistoryAsync(Guid caseId, int? offset, int? limit, HttpContext http,
        CaseDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken token)
    {
        Dictionary<string, string[]> errors = [];
        ValidatePage(offset, limit, errors);
        if (errors.Count > 0) return ApiProblem.InvalidFields(errors);

        List<CaseHistory> events;
        int start = offset ?? 0;
        int size = limit ?? ListLimit;
        await using (var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token))
        {
            if (await cases.LockAsync(caseId, transaction.GetDbTransaction(), token) is null) return Unavailable();
            events = await database.CaseHistory.AsNoTracking()
                .Where(x => x.CaseId == caseId && (x.ChangeKind == "CaseClosed" || x.ChangeKind == "CaseReopened"))
                .OrderByDescending(x => x.OccurredAt).ThenBy(x => x.ChangeId)
                .Skip(start).Take(size + 1).ToListAsync(token);
            await transaction.CommitAsync(token);
        }

        var items = events.Take(size).Select(x => new
        {
            x.ChangeId, x.ChangeKind, x.DecisionReason, x.ActorAccountId, x.OccurredAt,
            snapshot = x.ChangeKind == "CaseClosed" && x.BeforeAfterFacts is { } json
                ? JsonSerializer.Deserialize<ClosureSnapshot>(json)
                : null,
        }).ToArray();
        TenantContext actor = Required(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect("Case.ReadClosureHistory", actor.AccountId,
            actor.TenantId, actor.OrganizationId, ResourceKind, caseId) { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items, nextOffset = events.Count > size ? (int?)checked(start + size) : null });
    }

    private sealed record ClosureSnapshot(Guid EvidenceDocumentId, Guid EvidenceVersionId, string CaseVersion,
        IReadOnlyList<CaseClosureClaimVersion> Claims, IReadOnlyList<CaseClosurePaymentVersion> Payments);
}

internal sealed record CloseCaseInput(string? Reason, Guid EvidenceDocumentId, Guid EvidenceVersionId);
