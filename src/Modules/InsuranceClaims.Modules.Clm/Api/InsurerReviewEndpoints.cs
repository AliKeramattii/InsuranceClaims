using System.Buffers.Binary;
using System.Buffers.Text;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class InsurerReferralEndpoints
{
    private static Task<IResult> StartReviewAsync(Guid referralId, InsurerReviewInput body, HttpContext http,
        ClmDbContext database, ICurrentInsurer current, IOrganizationRelationshipAuthority relationships,
        ICaseDirectory cases, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken) =>
        ChangeReviewAsync(referralId, body.ClaimVersionNumber, "UnderReview", null, start: true, http,
            database, current, relationships, cases, audit, ledger, clock, cancellationToken);

    private static Task<IResult> RespondAsync(Guid referralId, InsurerResponseInput body, HttpContext http,
        ClmDbContext database, ICurrentInsurer current, IOrganizationRelationshipAuthority relationships,
        ICaseDirectory cases, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken) =>
        IsResponse(body.Outcome, body.Reason)
            ? ChangeReviewAsync(referralId, body.ClaimVersionNumber, body.Outcome!, body.Reason?.Trim(), start: false,
                http, database, current, relationships, cases, audit, ledger, clock, cancellationToken)
            : Task.FromResult<IResult>(ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["outcome"] = ["Select one of the five outcomes. A reason of up to 500 characters is required except for Accepted."],
            }));

    internal static bool IsResponse(string? outcome, string? reason) =>
        outcome is ("Accepted" or "RequiresCorrection" or "AwaitingReassessment" or "CorrectableRejection" or "FinalRejection")
        && (outcome == "Accepted" && reason is null
            || reason?.Trim() is { Length: > 0 and <= 500 } text && !text.Any(char.IsControl));

    private static async Task<IResult> ChangeReviewAsync(Guid referralId, int version, string outcome, string? reason,
        bool start, HttpContext http, ClmDbContext database, ICurrentInsurer current,
        IOrganizationRelationshipAuthority relationships, ICaseDirectory cases, IAuditTrail audit,
        IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (version <= 0)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["claimVersionNumber"] = ["Must be greater than zero."],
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
        if (version != referral.ClaimVersionNumber || await writes.Versions.AnyAsync(
            x => x.CaseId == referral.CaseId && x.RequestId == referral.RequestId && x.VersionNumber > version, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "claim_version_changed");
        }
        if (parent.State != "Open" || claim.State != (start ? "Submitted" : "UnderReview"))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "claim_review_transition_invalid");
        }

        DateTimeOffset now = clock.GetUtcNow();
        claim.State = outcome;
        claim.UpdatedAt = now;
        writes.ReviewEvents.Add(new ClaimReviewEvent
        {
            OwnerTenantId = claim.OwnerTenantId, ReferralId = referralId, Sequence = start ? 1 : 2,
            Outcome = outcome, Reason = reason, ActorAccountId = actor.AccountId, OccurredAt = now,
        });
        try
        {
            await writes.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed);
        }
        string action = start ? TenantOperations.StartInsurerClaimReviews.Code : TenantOperations.RespondToInsurerClaimReferrals.Code;
        string eventType = start ? "ClaimReviewStarted" : "ClaimResponseRecorded";
        await audit.AppendAsync(shared, new AuditEffect(action, actor.AccountId, claim.OwnerTenantId, actor.OrganizationId,
            "ClaimRequest", claim.RequestId) { ResourceVersion = Base64Url.EncodeToString(claim.RowVersion), OutcomeCode = outcome },
            cancellationToken);
        await ledger.EnqueueAsync(shared, new OutboxMessage(claim.OwnerTenantId, "ClaimRequest", claim.RequestId,
            BinaryPrimitives.ReadInt64BigEndian(claim.RowVersion), eventType), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetTag(http, claim.RowVersion);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new InsurerReferralDetail(referralId, version, referral.SubmittedAt, outcome));
    }

    private static string Tag(byte[] version) => $"\"{Base64Url.EncodeToString(version)}\"";
    private static void SetTag(HttpContext http, byte[] version) => http.Response.Headers.ETag = Tag(version);
    private sealed record ReferralTenant(TenantContext? Context) : ICurrentTenant;
}

internal sealed record InsurerReviewInput(int ClaimVersionNumber);
internal sealed record InsurerResponseInput(int ClaimVersionNumber, string? Outcome, string? Reason);
