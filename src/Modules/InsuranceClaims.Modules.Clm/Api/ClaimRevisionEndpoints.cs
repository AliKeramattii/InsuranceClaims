using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private static async Task<IResult> GetClaimResponseAsync(Guid caseId, Guid requestId, int version, HttpContext http,
        ClmDbContext database, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken cancellationToken)
    {
        ReferralResponse? response = await ResponseForVersionAsync(database, caseId, requestId, version, cancellationToken);
        if (response is null)
        {
            return Unavailable();
        }

        TenantContext actor = Tenant(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect("ClaimResponse.Read", actor.AccountId, actor.TenantId,
            actor.OrganizationId, "ClaimReferral", response.ReferralId) { AuditKind = "SensitiveAccess" }, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { claimVersionNumber = version, response.Outcome, response.Reason, response.OccurredAt });
    }

    private static async Task<IResult> ReviseClaimAsync(Guid caseId, Guid requestId, ClaimRevisionInput body, HttpContext http,
        ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IAuditTrail audit, IOperationLedger ledger,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        string? reason = body.Reason?.Trim();
        if (reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["reason"] = ["Required, maximum 500 characters."] });
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        CaseStatus? parent = await cases.LockAsync(caseId, transaction.GetDbTransaction(), cancellationToken);
        ClaimRequest? claim = await database.Requests.SingleOrDefaultAsync(
            x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        if (parent is null || claim is null)
        {
            return Unavailable();
        }
        if (Precondition(http, claim) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open" || claim.State is not ("RequiresCorrection" or "AwaitingReassessment" or "CorrectableRejection"))
        {
            return Conflict("claim_not_revisable");
        }

        ClaimVersion previous = await CurrentVersionAsync(database, caseId, requestId, cancellationToken);
        var outcome = await ResponseForVersionAsync(database, caseId, requestId, previous.VersionNumber, cancellationToken);
        if (outcome is null || outcome.Outcome != claim.State || previous.VersionNumber == int.MaxValue)
        {
            return Conflict("claim_not_revisable");
        }
        if (await RevisionNeedsFinancialReviewAsync(database, caseId, requestId, cancellationToken))
        {
            return Conflict("claim_revision_financial_review_required");
        }

        ClaimVersion revision = new()
        {
            OwnerTenantId = claim.OwnerTenantId, CaseId = caseId, RequestId = requestId,
            VersionNumber = previous.VersionNumber + 1, RevisionReason = reason,
            ClaimKind = previous.ClaimKind, RecipientPartyId = previous.RecipientPartyId,
            InsurerOrganizationId = outcome.InsurerOrganizationId,
            PolicySide = previous.PolicySide, PolicyCoverage = previous.PolicyCoverage,
            AssessmentAssignmentId = outcome.Outcome == "AwaitingReassessment" ? null : previous.AssessmentAssignmentId,
            AssessmentReportVersion = outcome.Outcome == "AwaitingReassessment" ? null : previous.AssessmentReportVersion,
        };
        database.Versions.Add(revision);
        var existing = await DraftItems(database, previous).AsNoTracking().ToListAsync(cancellationToken);
        database.DraftItems.AddRange(existing.Select(item => new ClaimDraftItem
        {
            OwnerTenantId = item.OwnerTenantId, CaseId = caseId, RequestId = requestId,
            ClaimVersionNumber = revision.VersionNumber, ItemId = item.ItemId, Position = item.Position,
            Description = item.Description, AffectedPartyId = item.AffectedPartyId,
        }));
        claim.State = "Revising";
        return await SaveDraftChangeAsync(transaction, database, claim, revision, http, Tenant(tenant),
            TenantOperations.ReviseClaimRequests.Code, "ClaimRevisionCreated", audit, ledger, clock, cancellationToken);
    }

    private static async Task<bool> RevisionNeedsFinancialReviewAsync(ClmDbContext database, Guid caseId, Guid requestId,
        CancellationToken token) =>
        await database.AmountDecisions.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId, token)
        || await database.PaymentVersions.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId && x.State == "Valid", token);

    private static Task<ReferralResponse?> ResponseForVersionAsync(ClmDbContext database, Guid caseId, Guid requestId,
        int version, CancellationToken cancellationToken) =>
        (from referral in database.Referrals
         join review in database.ReviewEvents on new { referral.OwnerTenantId, referral.ReferralId }
             equals new { review.OwnerTenantId, review.ReferralId }
         where referral.CaseId == caseId && referral.RequestId == requestId && referral.ClaimVersionNumber == version
             && review.Sequence == 2
         select new ReferralResponse(referral.ReferralId, referral.InsurerOrganizationId, review.Outcome, review.Reason,
             review.OccurredAt)).SingleOrDefaultAsync(cancellationToken);

    private sealed record ReferralResponse(Guid ReferralId, Guid InsurerOrganizationId, string Outcome, string? Reason,
        DateTimeOffset OccurredAt);
}

internal sealed record ClaimRevisionInput(string? Reason);
