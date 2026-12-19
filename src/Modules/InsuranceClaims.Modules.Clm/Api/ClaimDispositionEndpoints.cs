using System.Data;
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
    private static async Task<IResult> RecordDispositionAsync(Guid caseId, Guid requestId, ClaimDispositionInput body,
        HttpContext http, ClmDbContext database, ICaseDirectory cases, ICaseDocumentVersions documents, ICurrentTenant tenant,
        IAuditTrail audit, IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        string? reason = body.Reason?.Trim();
        if (reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl)
            || body.EvidenceDocumentId == Guid.Empty || body.EvidenceVersionId == Guid.Empty
            || body.Outcome is not (null or Cancelled))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["disposition"] = ["A reason and exact evidence version are required. The only explicit outcome is Cancelled."],
            });
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
        var claim = await database.Requests.SingleOrDefaultAsync(
            x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        if (parent is null || claim is null)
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

        string operation = TenantOperations.RecordClaimDisposition.Code;
        if (http.RequestServices.GetService<IFreshMfaEvidence>() is not { } mfa
            || !await mfa.IsValidAsync(http, operation, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }

        ClaimSettlementFacts facts = await ReadSettlementFactsAsync(database, claim, caseOpen: true, cancellationToken);
        if (facts.Disposed)
        {
            return Conflict("claim_already_disposed");
        }

        string? outcome;
        if (body.Outcome == Cancelled)
        {
            if ((await CancellationBlockersAsync(database, claim, facts, cancellationToken)).Count > 0)
            {
                return Conflict("claim_disposition_blocked");
            }
            outcome = Cancelled;
        }
        else
        {
            outcome = ClaimSettlementReadiness.Evaluate(facts).ProposedOutcome;
        }
        if (outcome is null)
        {
            return Conflict("claim_disposition_blocked");
        }

        TenantContext actor = Tenant(tenant);
        if (http.RequestServices.GetService<IClaimDispositionEvidence>() is not { } evidence
            || !await documents.IsAvailableAsync(caseId, body.EvidenceDocumentId, body.EvidenceVersionId, cancellationToken)
            || !await evidence.IsVerifiedAsync(actor, caseId, requestId, facts.ClaimVersionNumber, outcome,
                body.EvidenceDocumentId, body.EvidenceVersionId, shared, cancellationToken))
        {
            return Conflict("claim_disposition_evidence_unavailable");
        }

        ClaimDisposition decision = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, ClaimVersionNumber = facts.ClaimVersionNumber,
            Outcome = outcome, Reason = reason, EvidenceDocumentId = body.EvidenceDocumentId, EvidenceVersionId = body.EvidenceVersionId,
            ActorAccountId = actor.AccountId, RecordedAt = clock.GetUtcNow(),
        };
        database.Dispositions.Add(decision);
        if (outcome == Cancelled)
        {
            claim.State = Cancelled;
            claim.CancellationReason = reason;
        }
        claim.UpdatedAt = decision.RecordedAt;
        database.Entry(claim).Property(x => x.UpdatedAt).IsModified = true;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        await RecordAsync(shared, claim, actor, operation, outcome == Cancelled ? DraftCancelled : "ClaimDispositionRecorded",
            audit, ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetETag(http, VersionOf(claim));
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(DispositionDetail(decision));
    }

    private static async Task<IReadOnlyList<string>> CancellationBlockersAsync(ClmDbContext database, ClaimRequest claim,
        ClaimSettlementFacts facts, CancellationToken token)
    {
        List<string> blockers = [];
        if (!facts.CaseOpen) blockers.Add("case_not_open");
        if (facts.Disposed) blockers.Add("claim_already_disposed");
        if (claim.State is not ("Submitted" or "UnderReview" or "RequiresCorrection" or "AwaitingReassessment"
            or "CorrectableRejection" or "Revising" or "FinalRejection" or "Accepted"))
        {
            blockers.Add("claim_not_cancellable");
        }
        if (facts.OpenObjection) blockers.Add("claim_objection_pending");
        if (facts.OpenDiscrepancy) blockers.Add("financial_discrepancy_open");
        if (facts.Paid != 0 || facts.Approval?.AmountRials > 0
            || await database.PaymentVersions.AnyAsync(x => x.CaseId == claim.CaseId && x.RequestId == claim.RequestId
                && x.State == "Valid", token))
        {
            blockers.Add("claim_cancellation_financial_history");
        }
        return blockers;
    }

    private static async Task<IResult> GetDispositionAsync(Guid caseId, Guid requestId, HttpContext http,
        ClmDbContext database, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken cancellationToken)
    {
        var decision = await database.Dispositions.Where(x => x.CaseId == caseId && x.RequestId == requestId)
            .OrderByDescending(x => x.ClaimVersionNumber).FirstOrDefaultAsync(cancellationToken);
        if (decision is null)
        {
            return Unavailable();
        }

        TenantContext actor = Tenant(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect("ClaimDisposition.Read", actor.AccountId, actor.TenantId,
            actor.OrganizationId, "ClaimRequest", requestId) { AuditKind = "SensitiveAccess" }, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(DispositionDetail(decision));
    }

    private static object DispositionDetail(ClaimDisposition decision) => new
    {
        decision.ClaimVersionNumber, decision.Outcome, decision.Reason, decision.EvidenceDocumentId,
        decision.EvidenceVersionId, decision.ActorAccountId, decision.RecordedAt,
    };
}

internal sealed record ClaimDispositionInput(string? Reason, Guid EvidenceDocumentId, Guid EvidenceVersionId, string? Outcome);
