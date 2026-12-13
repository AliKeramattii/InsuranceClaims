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
            || body.EvidenceDocumentId == Guid.Empty || body.EvidenceVersionId == Guid.Empty)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["disposition"] = ["A reason and the exact evidence document version are required."],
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

        var version = await CurrentVersionAsync(database, caseId, requestId, cancellationToken);
        if (await database.Dispositions.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId
            && x.ClaimVersionNumber == version.VersionNumber, cancellationToken))
        {
            return Conflict("claim_already_disposed");
        }

        if (await database.OpenObjections(caseId).AnyAsync(objection => database.Referrals.Any(referral =>
                referral.CaseId == caseId && referral.ReferralId == objection.ReferralId && referral.RequestId == requestId),
                cancellationToken)
            || await database.PaymentDiscrepancies.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId
                && x.State == "Open", cancellationToken))
        {
            return Conflict("claim_disposition_blocked");
        }

        var approved = await database.AmountDecisions.Where(x => x.CaseId == caseId && x.RequestId == requestId)
            .OrderByDescending(x => x.VersionNumber).FirstOrDefaultAsync(cancellationToken);
        var payments = CurrentPaymentVersions(database, caseId, requestId).Where(x => x.State == "Valid");
        string outcome;
        if (claim.State == "Accepted" && approved is not null && approved.ClaimVersionNumber == version.VersionNumber
            && await payments.SumAsync(x => x.AmountRials, cancellationToken) == approved.AmountRials)
        {
            outcome = approved.AmountRials == 0 ? "ZeroApproved" : "Settled";
        }
        else if (claim.State == "FinalRejection" && approved is null && !await payments.AnyAsync(cancellationToken))
        {
            outcome = "FinalRejectionResolved";
        }
        else
        {
            return Conflict("claim_disposition_blocked");
        }

        TenantContext actor = Tenant(tenant);
        if (http.RequestServices.GetService<IClaimDispositionEvidence>() is not { } evidence
            || !await documents.IsAvailableAsync(caseId, body.EvidenceDocumentId, body.EvidenceVersionId, cancellationToken)
            || !await evidence.IsVerifiedAsync(actor, caseId, requestId, version.VersionNumber, outcome,
                body.EvidenceDocumentId, body.EvidenceVersionId, shared, cancellationToken))
        {
            return Conflict("claim_disposition_evidence_unavailable");
        }

        ClaimDisposition decision = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, ClaimVersionNumber = version.VersionNumber,
            Outcome = outcome, Reason = reason, EvidenceDocumentId = body.EvidenceDocumentId, EvidenceVersionId = body.EvidenceVersionId,
            ActorAccountId = actor.AccountId, RecordedAt = clock.GetUtcNow(),
        };
        database.Dispositions.Add(decision);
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
        await RecordAsync(shared, claim, actor, operation, "ClaimDispositionRecorded", audit, ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetETag(http, VersionOf(claim));
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(DispositionDetail(decision));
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

internal sealed record ClaimDispositionInput(string? Reason, Guid EvidenceDocumentId, Guid EvidenceVersionId);
