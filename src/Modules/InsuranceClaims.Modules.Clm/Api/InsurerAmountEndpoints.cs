using System.Buffers.Binary;
using System.Buffers.Text;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class InsurerReferralEndpoints
{
    internal static bool Balanced(IReadOnlyList<VerifiedShare>? shares, decimal amount)
    {
        if (shares == null || shares.Count == 0 || amount <= 0) return false;
        HashSet<Guid> parties = [];
        decimal remaining = amount;
        foreach (var share in shares)
        {
            if (share == null || share.PartyId == Guid.Empty || !parties.Add(share.PartyId)
                || share.AmountRials <= 0 || decimal.Truncate(share.AmountRials) != share.AmountRials
                || share.AmountRials > remaining || share.EvidenceId == Guid.Empty || share.EvidenceVersionId == Guid.Empty)
                return false;
            remaining -= share.AmountRials;
        }
        return remaining == 0;
    }

    private static async Task<IResult> ApproveAmountAsync(Guid referralId, ApprovedAmountInput body, HttpContext http,
        ClmDbContext database, ICurrentInsurer current, IOrganizationRelationshipAuthority relationships,
        ICaseDirectory cases, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (!ClaimDraftEndpoints.TryParseRials(body.AmountRials, out decimal amount) || body.ClaimVersionNumber <= 0
            || body.EvidenceDocumentId == Guid.Empty || body.EvidenceVersionId == Guid.Empty)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["amount"] = ["An exact amount in rials, claim version and evidence document version are required."],
            });
        }

        InsurerContext actor = current.Context!;
        var active = await relationships.ListActiveRelationshipsForInsurerAsync(actor.OrganizationId, cancellationToken);
        ClaimReferral? referral = await Visible(database, actor.OrganizationId, active)
            .SingleOrDefaultAsync(x => x.ReferralId == referralId, cancellationToken);
        if (referral is null)
        {
            return new ApiProblem(StatusCodes.Status404NotFound);
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAuthorizedAsync(referral.OwnerTenantId, referral.CaseId, shared, cancellationToken);
        var authority = await relationships.LockActiveAsync(referral.OwnerTenantId, actor.OrganizationId, shared, cancellationToken);
        if (parent is null || authority is null || authority.RelationshipId != referral.RelationshipId
            || authority.ProposalVersionId != referral.RelationshipProposalVersionId)
        {
            return new ApiProblem(StatusCodes.Status404NotFound);
        }

        await using ClmDbContext writes = ClmDbContext.Create(shared.Connection!,
            new ReferralTenant(new TenantContext(actor.AccountId, actor.MembershipId, actor.OrganizationId, referral.OwnerTenantId)));
        await writes.Database.UseTransactionAsync(shared, cancellationToken);
        ClaimRequest claim = await writes.Requests.SingleAsync(
            x => x.CaseId == referral.CaseId && x.RequestId == referral.RequestId, cancellationToken);
        var condition = http.Request.Headers.IfMatch;
        if (condition.Count == 0)
        {
            return new ApiProblem(StatusCodes.Status428PreconditionRequired);
        }
        if (condition.Count != 1 || !string.Equals(condition[0], Tag(claim.RowVersion), StringComparison.Ordinal))
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed);
        }

        if (parent.State != "Open" || claim.State != "Accepted" || body.ClaimVersionNumber != referral.ClaimVersionNumber
            || await writes.Versions.AnyAsync(x => x.CaseId == claim.CaseId && x.RequestId == claim.RequestId
                && x.VersionNumber > referral.ClaimVersionNumber, cancellationToken)
            || !await writes.ReviewEvents.AnyAsync(x => x.ReferralId == referralId && x.Sequence == 2 && x.Outcome == "Accepted",
                cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "claim_acceptance_required");
        }
        if (await writes.AmountDecisions.AnyAsync(x => x.CaseId == claim.CaseId && x.RequestId == claim.RequestId, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "approved_amount_already_recorded");
        }

        string operation = TenantOperations.ApproveInsurerClaimAmounts.Code;
        if (http.RequestServices.GetService<IFreshMfaEvidence>() is not { } mfa
            || !await mfa.IsValidAsync(http, operation, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }
        if (http.RequestServices.GetService<IApprovedAmountEvidence>() is not { } evidence
            || !await evidence.IsVerifiedAsync(actor, referralId, referral.ClaimVersionNumber, amount, body.EvidenceDocumentId,
                body.EvidenceVersionId, shared, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "amount_evidence_unavailable");
        }

        if (evidence is IAllocatedAmountEvidence allocations && amount > 0)
        {
            var shares = (await allocations.ResolveAsync(actor, referralId, referral.ClaimVersionNumber, amount,
                body.EvidenceDocumentId, body.EvidenceVersionId, shared, cancellationToken))?.ToArray();
            if (parent.LossKind is not ("Financial" or "Both") || !Balanced(shares, amount)
                || !await cases.AreAllAuthorizedPartiesAsync(claim.OwnerTenantId, claim.CaseId,
                    shares!.Select(x => x.PartyId).ToArray(), shared, cancellationToken))
                return new ApiProblem(409, "amount_evidence_unavailable");
            writes.Allocations.AddRange(shares!.Select(x => new RecipientAllocation
            {
                OwnerTenantId = claim.OwnerTenantId, CaseId = claim.CaseId, RequestId = claim.RequestId,
                DecisionVersion = 1, PartyId = x.PartyId, AmountRials = x.AmountRials,
                EvidenceId = x.EvidenceId, EvidenceVersionId = x.EvidenceVersionId,
            }));
        }

        DateTimeOffset now = clock.GetUtcNow();
        writes.AmountDecisions.Add(new ClaimAmountDecision
        {
            OwnerTenantId = claim.OwnerTenantId, CaseId = claim.CaseId, RequestId = claim.RequestId, VersionNumber = 1,
            ClaimVersionNumber = referral.ClaimVersionNumber, ReferralId = referralId, ResponseSequence = 2,
            AmountRials = amount, EvidenceDocumentId = body.EvidenceDocumentId, EvidenceVersionId = body.EvidenceVersionId,
            RecordedByAccountId = actor.AccountId, RecordedAt = now,
        });
        claim.UpdatedAt = now;
        writes.Entry(claim).Property(x => x.UpdatedAt).IsModified = true;
        try
        {
            await writes.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed);
        }

        await audit.AppendAsync(shared, new AuditEffect(operation, actor.AccountId, claim.OwnerTenantId, actor.OrganizationId,
            "ClaimRequest", claim.RequestId) { ResourceVersion = Base64Url.EncodeToString(claim.RowVersion) }, cancellationToken);
        await ledger.EnqueueAsync(shared, new OutboxMessage(claim.OwnerTenantId, "ClaimRequest", claim.RequestId,
            BinaryPrimitives.ReadInt64BigEndian(claim.RowVersion), "ApprovedAmountRecorded"), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        SetTag(http, claim.RowVersion);
        return Results.Ok(new { approvalVersion = 1, claimVersionNumber = referral.ClaimVersionNumber,
            amountRials = ClaimFinancialSummary.Rials(amount), recordedAt = now });
    }
}

internal sealed record ApprovedAmountInput(int ClaimVersionNumber, string? AmountRials, Guid EvidenceDocumentId,
    Guid EvidenceVersionId);
