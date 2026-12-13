using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private static async Task<IResult> ListObjectionsAsync(Guid caseId, Guid requestId, int version, int? offset,
        HttpContext http, ClmDbContext database, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken cancellationToken)
    {
        int skip = offset ?? 0;
        if (skip < 0 || skip > int.MaxValue - ListLimit)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["offset"] = ["Invalid offset."] });
        }

        Guid? referralId = await FindResponseAsync(database, caseId, requestId, version, cancellationToken);
        if (referralId is null)
        {
            return Unavailable();
        }
        var records = await database.Objections.Where(x => x.ReferralId == referralId)
            .OrderBy(x => x.RecordedAt).ThenBy(x => x.ObjectionId).Skip(skip).Take(ListLimit + 1)
            .ToListAsync(cancellationToken);
        TenantContext actor = Tenant(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect("ClaimObjection.Read", actor.AccountId, actor.TenantId,
            actor.OrganizationId, "ClaimReferral", referralId.Value) { AuditKind = "SensitiveAccess" }, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new
        {
            items = records.Take(ListLimit).Select(x => ObjectionDetail(x, version)),
            nextOffset = records.Count > ListLimit ? (int?)(skip + ListLimit) : null,
        });
    }

    private static async Task<IResult> RegisterObjectionAsync(Guid caseId, Guid requestId, int version,
        ClaimObjectionInput body, HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant,
        ICaseDocumentVersions documents, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        string? reason = body.Reason?.Trim();
        if (reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["reason"] = ["Required, maximum 500 characters."] });
        }
        if (body.EvidenceDocumentId.HasValue != body.EvidenceVersionId.HasValue
            || body.EvidenceDocumentId == Guid.Empty || body.EvidenceVersionId == Guid.Empty)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["evidenceVersionId"] = ["Use a document and its exact version together."] });
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
        ClaimRequest? claim = await database.Requests.SingleOrDefaultAsync(
            x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        Guid? referralId = await FindResponseAsync(database, caseId, requestId, version, cancellationToken);
        if (parent is null || claim is null || referralId is null)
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
        if (body.EvidenceDocumentId is { } documentId
            && !await documents.IsAvailableAsync(caseId, documentId, body.EvidenceVersionId!.Value, cancellationToken))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["evidenceVersionId"] = ["Use an available version from this case."] });
        }

        TenantContext actor = Tenant(tenant);
        ClaimObjection objection = new()
        {
            OwnerTenantId = actor.TenantId, ReferralId = referralId.Value, CaseId = caseId, ObjectionId = Guid.NewGuid(),
            Reason = reason, EvidenceDocumentId = body.EvidenceDocumentId, EvidenceVersionId = body.EvidenceVersionId,
            RecordedAt = clock.GetUtcNow(), RecordedByAccountId = actor.AccountId,
        };
        database.Objections.Add(objection);
        claim.UpdatedAt = objection.RecordedAt;
        database.Entry(claim).Property(x => x.UpdatedAt).IsModified = true;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        await RecordAsync(shared, claim, actor, TenantOperations.RegisterClaimObjections.Code, "ClaimObjectionRegistered",
            audit, ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetETag(http, VersionOf(claim));
        http.Response.Headers.CacheControl = "no-store";
        return Results.Json(ObjectionDetail(objection, version), statusCode: StatusCodes.Status201Created);
    }

    private static Task<Guid?> FindResponseAsync(ClmDbContext database, Guid caseId, Guid requestId, int version,
        CancellationToken cancellationToken) =>
        (from referral in database.Referrals
         join review in database.ReviewEvents on new { referral.OwnerTenantId, referral.ReferralId }
             equals new { review.OwnerTenantId, review.ReferralId }
         where referral.CaseId == caseId && referral.RequestId == requestId && referral.ClaimVersionNumber == version
             && review.Sequence == 2
         select (Guid?)referral.ReferralId).SingleOrDefaultAsync(cancellationToken);

    private static object ObjectionDetail(ClaimObjection objection, int version) => new
    {
        objection.ObjectionId, claimVersionNumber = version, state = "PendingValidation",
        objection.Reason, objection.EvidenceDocumentId, objection.EvidenceVersionId,
        objection.RecordedAt, objection.RecordedByAccountId,
    };
}

internal sealed record ClaimObjectionInput(string? Reason, Guid? EvidenceDocumentId, Guid? EvidenceVersionId);
