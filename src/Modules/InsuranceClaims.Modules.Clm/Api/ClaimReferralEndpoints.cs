using System.Data.Common;
using System.Text.Json.Serialization;
using InsuranceClaims.Modules.Asm.Contracts;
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
    private static async Task<IResult> GetSubmissionReadinessAsync(Guid caseId, Guid requestId, HttpContext http,
        ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IOrganizationRelationshipAuthority relationships,
        IApprovedAssessmentReports reports, CancellationToken cancellationToken)
    {
        CurrentDraft? draft = await ReadDraftAsync(database, caseId, requestId, cancellationToken);
        CaseStatus? parent = draft is null ? null : await cases.FindAsync(caseId, cancellationToken);
        if (draft is null || parent is null)
        {
            return Unavailable();
        }

        List<string> blockers = [];
        if (parent.State != "Open")
        {
            blockers.Add("case_not_open");
        }
        if (!CanEditClaim(draft.Request.State))
        {
            blockers.Add("claim_not_draft");
        }
        if (await ReplacementBlockerAsync(database, draft.Request, draft.Version.InsurerOrganizationId, cancellationToken) is { } replacementBlocker)
        {
            blockers.Add(replacementBlocker);
        }
        if (draft.Request.State == "Revising" && await RevisionNeedsFinancialReviewAsync(database, caseId, requestId, cancellationToken))
        {
            blockers.Add("claim_revision_financial_review_required");
        }

        if (draft.Version.InsurerOrganizationId is not { } insurer)
        {
            blockers.Add("insurer_required");
        }
        else
        {
            var available = await relationships.ListActiveInsurersAsync(Tenant(tenant).TenantId, cancellationToken);
            if (!available.Any(x => x.OrganizationId == insurer))
            {
                blockers.Add("insurer_relationship_unavailable");
            }
        }

        if (draft.Version.RecipientPartyId is not { } recipient)
        {
            blockers.Add("recipient_required");
        }
        else if (!await cases.AreAllPartiesAsync(caseId, [recipient], cancellationToken))
        {
            blockers.Add("recipient_not_in_case");
        }

        switch (draft.Version.ClaimKind)
        {
            case "Financial" when parent.LossKind == "Bodily":
                blockers.Add("bodily_report_evidence_unavailable");
                break;
            case "Financial":
                if (draft.Version.AssessmentAssignmentId is not { } assignment
                    || draft.Version.AssessmentReportVersion is not { } version
                    || !await reports.IsApprovedAsync(caseId, assignment, version, cancellationToken))
                {
                    blockers.Add("approved_report_required");
                }
                break;
            case "Bodily":
                blockers.Add("bodily_report_evidence_unavailable");
                break;
            default:
                blockers.Add("claim_kind_required");
                break;
        }

        // The approved sources for these independent prerequisites are still unavailable.
        List<Guid?> itemParties = await DraftItems(database, draft.Version)
            .Select(x => x.AffectedPartyId).ToListAsync(cancellationToken);
        if (itemParties.Count == 0)
        {
            blockers.Add("claim_items_required");
        }
        else if (!await cases.AreAllPartiesAsync(caseId,
            [.. itemParties.OfType<Guid>().Distinct()], cancellationToken))
        {
            blockers.Add("claim_item_party_not_in_case");
        }
        if (await PolicySlotBlockerAsync(cases, draft.Version, cancellationToken) is { } policyBlocker)
        {
            blockers.Add(policyBlocker);
        }
        blockers.Add("coverage_evidence_unavailable");
        blockers.Add("eligible_claim_items_unavailable");
        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(draft.Request));
        return Results.Ok(new { blockers });
    }

    private static async Task<IResult> GetReferralDestinationAsync(Guid caseId, Guid requestId, HttpContext http,
        ClmDbContext database, ICurrentTenant tenant, IOrganizationRelationshipAuthority relationships,
        CancellationToken cancellationToken)
    {
        CurrentDraft? draft = await ReadDraftAsync(database, caseId, requestId, cancellationToken);
        if (draft is null)
        {
            return Unavailable();
        }

        IReadOnlyList<RelatedInsurer> insurers = await relationships.ListActiveInsurersAsync(
            Tenant(tenant).TenantId, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(draft.Request));
        return Results.Ok(new ClaimReferralDestination(draft.Version.InsurerOrganizationId, insurers));
    }

    private static async Task<IResult> SetReferralDestinationAsync(Guid caseId, Guid requestId,
        ClaimReferralDestinationInput body, HttpContext http, ClmDbContext database, ICaseDirectory cases,
        ICurrentTenant tenant, IOrganizationRelationshipAuthority relationships, IAuditTrail audit,
        IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (body.InsurerOrganizationId == Guid.Empty)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["insurerOrganizationId"] = ["Must identify an insurer organization, or be null."],
            });
        }

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        DbTransaction shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
        ClaimRequest? request = await database.Requests
            .SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        if (request is null || parent is null)
        {
            return Unavailable();
        }

        if (Precondition(http, request) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open" || request.State != Draft)
        {
            return Conflict("claim_not_editable");
        }

        TenantContext actor = Tenant(tenant);
        if (body.InsurerOrganizationId is { } insurer && await relationships.LockActiveAsync(
                actor.TenantId, insurer, shared, cancellationToken) is null)
        {
            return Conflict("insurer_relationship_unavailable");
        }

        ClaimVersion version = await database.Versions.SingleAsync(x => x.CaseId == caseId && x.RequestId == requestId
            && x.VersionNumber == InitialVersion, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        version.InsurerOrganizationId = body.InsurerOrganizationId;
        return await SaveDraftChangeAsync(transaction, database, request, version, http, actor,
            "ClaimDraft.SetReferralDestination", "ClaimReferralDestinationChanged", audit, ledger,
            clock, cancellationToken);
    }
}

internal sealed record ClaimReferralDestinationInput([property: JsonRequired] Guid? InsurerOrganizationId);
internal sealed record ClaimReferralDestination(Guid? InsurerOrganizationId, IReadOnlyList<RelatedInsurer> AvailableInsurers);
