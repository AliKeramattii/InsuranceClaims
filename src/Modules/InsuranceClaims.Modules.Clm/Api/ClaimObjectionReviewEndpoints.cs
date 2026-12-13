using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private static async Task<IResult> ReviewObjectionAsync(Guid caseId, Guid requestId, int version, Guid objectionId,
        ObjectionReviewInput body, HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant,
        ICaseDocumentVersions documents, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        string? reason = body.Reason?.Trim();
        bool internalReview = body.State == "UnderReview";
        if (body.State is not ("UnderReview" or "ValidOpen" or "Invalid" or "Resolved")
            || reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl)
            || (internalReview
                ? body.EvidenceDocumentId is not null || body.EvidenceVersionId is not null
                : body.EvidenceDocumentId is null || body.EvidenceVersionId is null
                    || body.EvidenceDocumentId == Guid.Empty || body.EvidenceVersionId == Guid.Empty))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["review"] = ["Select a supported outcome and reason. A determination requires an exact evidence document version."],
            });
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
        ClaimRequest? claim = await database.Requests.SingleOrDefaultAsync(
            x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        ReferralResponse? response = await ResponseForVersionAsync(database, caseId, requestId, version, cancellationToken);
        if (parent is null || claim is null || response is null
            || !await database.Objections.AnyAsync(x => x.ReferralId == response.ReferralId && x.ObjectionId == objectionId,
                cancellationToken))
        {
            return Unavailable();
        }
        if (Precondition(http, claim) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open")
        {
            return Conflict("case_not_open");
        }

        var previous = await database.ObjectionReviews.Where(x => x.ReferralId == response.ReferralId && x.ObjectionId == objectionId)
            .OrderByDescending(x => x.Sequence).FirstOrDefaultAsync(cancellationToken);
        if (!CanChangeObjection(previous?.State ?? "PendingValidation", body.State))
        {
            return Conflict("objection_transition_invalid");
        }

        TenantContext actor = Tenant(tenant);
        if (!internalReview && (http.RequestServices.GetService<IObjectionDeterminationEvidence>() is not { } evidence
            || !await documents.IsAvailableAsync(caseId, body.EvidenceDocumentId!.Value, body.EvidenceVersionId!.Value, cancellationToken)
            || !await evidence.IsVerifiedAsync(actor, response.ReferralId, objectionId, body.State, body.EvidenceDocumentId!.Value,
                body.EvidenceVersionId!.Value, shared, cancellationToken)))
        {
            return Conflict("objection_evidence_unavailable");
        }

        ClaimObjectionReview result = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, ReferralId = response.ReferralId, ObjectionId = objectionId,
            Sequence = (previous?.Sequence ?? 0) + 1, State = body.State, Reason = reason,
            EvidenceDocumentId = body.EvidenceDocumentId, EvidenceVersionId = body.EvidenceVersionId,
            RecordedAt = clock.GetUtcNow(), ActorAccountId = actor.AccountId,
        };
        database.ObjectionReviews.Add(result);
        claim.UpdatedAt = result.RecordedAt;
        database.Entry(claim).Property(x => x.UpdatedAt).IsModified = true;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        await RecordAsync(shared, claim, actor, TenantOperations.ReviewClaimObjections.Code, "ClaimObjectionReviewed",
            audit, ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(claim));
        return Results.Ok(ReviewDetail(result));
    }

    private static async Task<IResult> GetObjectionHistoryAsync(Guid caseId, Guid requestId, int version, Guid objectionId,
        HttpContext http, ClmDbContext database, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken cancellationToken)
    {
        ReferralResponse? response = await ResponseForVersionAsync(database, caseId, requestId, version, cancellationToken);
        if (response is null || !await database.Objections.AnyAsync(
                x => x.ReferralId == response.ReferralId && x.ObjectionId == objectionId, cancellationToken))
        {
            return Unavailable();
        }

        var history = await database.ObjectionReviews.Where(x => x.ReferralId == response.ReferralId && x.ObjectionId == objectionId)
            .OrderBy(x => x.Sequence).ToListAsync(cancellationToken);
        TenantContext actor = Tenant(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect("ClaimObjection.Read", actor.AccountId, actor.TenantId,
            actor.OrganizationId, "ClaimObjection", objectionId) { AuditKind = "SensitiveAccess" }, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items = history.Select(ReviewDetail) });
    }

    internal static bool CanChangeObjection(string before, string after) => (before, after) switch
    {
        ("PendingValidation", "UnderReview") => true,
        ("UnderReview", "ValidOpen" or "Invalid" or "Resolved") => true,
        ("ValidOpen", "Resolved") => true,
        _ => false,
    };

    private static object ReviewDetail(ClaimObjectionReview review) => new
    {
        review.Sequence, review.State, review.Reason, review.EvidenceDocumentId, review.EvidenceVersionId,
        review.ActorAccountId, review.RecordedAt,
    };
}

internal sealed record ObjectionReviewInput(string? State, string? Reason, Guid? EvidenceDocumentId, Guid? EvidenceVersionId);
