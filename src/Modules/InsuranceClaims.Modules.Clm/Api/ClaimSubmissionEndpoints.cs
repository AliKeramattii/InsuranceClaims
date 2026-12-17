using InsuranceClaims.Modules.Asm.Contracts;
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
    private static async Task<IResult> SubmitClaimAsync(Guid caseId, Guid requestId, HttpContext http,
        ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IOrganizationRelationshipAuthority relationships,
        IApprovedAssessmentReports reports, ICaseDocumentVersions documents, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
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
        if (parent.State != "Open" || !CanEditClaim(claim.State))
        {
            return Conflict("claim_not_submittable");
        }

        ClaimVersion version = await CurrentVersionAsync(database, caseId, requestId, cancellationToken);
        if (await ReplacementBlockerAsync(database, claim, version.InsurerOrganizationId, cancellationToken) is { } replacementBlocker)
        {
            return Conflict(replacementBlocker);
        }
        if (parent.LossKind == "Bodily" || version.ClaimKind != "Financial" || version.AssessmentAssignmentId is not { } assignment
            || version.AssessmentReportVersion is not { } reportVersion || version.RecipientPartyId is not { } recipient
            || version.InsurerOrganizationId is not { } insurer
            || !await reports.IsApprovedAsync(caseId, assignment, reportVersion, cancellationToken))
        {
            return Conflict("claim_not_ready_for_submission");
        }
        var parties = await DraftItems(database, version).Select(x => x.AffectedPartyId).ToListAsync(cancellationToken);
        if (parties.Count == 0 || !await cases.AreAllPartiesAsync(caseId,
            [recipient, .. parties.OfType<Guid>()], cancellationToken))
        {
            return Conflict("claim_not_ready_for_submission");
        }
        if (claim.State == "Revising")
        {
            if (await RevisionNeedsFinancialReviewAsync(database, caseId, requestId, cancellationToken))
            {
                return Conflict("claim_revision_financial_review_required");
            }
            ReferralResponse? previous = await ResponseForVersionAsync(database, caseId, requestId,
                version.VersionNumber - 1, cancellationToken);
            if (previous is null || insurer != previous.InsurerOrganizationId)
            {
                return Conflict("claim_revision_destination_fixed");
            }
            if (previous.Outcome == "AwaitingReassessment")
            {
                var prior = await database.Versions.SingleAsync(x => x.CaseId == caseId && x.RequestId == requestId
                    && x.VersionNumber == version.VersionNumber - 1, cancellationToken);
                if (prior.AssessmentAssignmentId is not { } priorAssignment || prior.AssessmentReportVersion is not { } priorReport
                    || !await reports.IsApprovedReassessmentAsync(caseId, assignment, reportVersion,
                        priorAssignment, priorReport, cancellationToken))
                {
                    return Conflict("linked_reassessment_required");
                }
            }
        }

        if (await PolicySlotBlockerAsync(cases, version, cancellationToken) is { } policyBlocker)
        {
            return Conflict(policyBlocker);
        }

        TenantContext actor = Tenant(tenant);
        var relationship = await relationships.LockActiveAsync(actor.TenantId, insurer, shared, cancellationToken);
        if (relationship is null)
        {
            return Conflict("insurer_relationship_unavailable");
        }
        if (http.RequestServices.GetService<IClaimReferralEvidence>() is not { } evidence
            || await evidence.VerifyAsync(actor, caseId, requestId, version.VersionNumber, VersionOf(claim),
                insurer, shared, cancellationToken) is not { } verified
            || verified.DocumentId == Guid.Empty || verified.DocumentVersionId == Guid.Empty
            || !await documents.IsAvailableAsync(caseId, verified.DocumentId, verified.DocumentVersionId, cancellationToken))
        {
            return Conflict("coverage_evidence_unavailable");
        }

        claim.State = "Submitted";
        database.Referrals.Add(new ClaimReferral
        {
            ReferralId = Guid.NewGuid(), OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId,
            ClaimVersionNumber = version.VersionNumber, InsurerOrganizationId = insurer,
            RelationshipId = relationship.RelationshipId, RelationshipProposalVersionId = relationship.ProposalVersionId,
            CoverageEvidenceDocumentId = verified.DocumentId, CoverageEvidenceVersionId = verified.DocumentVersionId,
            SubmittedAt = clock.GetUtcNow(),
        });
        return await SaveDraftChangeAsync(transaction, database, claim, version, http, actor,
            TenantOperations.SubmitClaimRequests.Code, "ClaimVersionSubmitted", audit, ledger, clock, cancellationToken);
    }
}
