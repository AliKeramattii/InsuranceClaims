using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Asm.Api;

internal static partial class AssessmentEndpoints
{
    private static async Task<IResult> ResolveRoundAsync(Guid caseId, Guid offerId, RoundResolutionInput body,
        HttpContext http, AsmDbContext database, ICaseDirectory cases, ICurrentTenant tenant,
        IOperationLedger ledger, IAuditTrail audit, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (body.Outcome is not ("Cancelled" or "Terminated"))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["outcome"] = ["Must be Cancelled or Terminated."],
            });
        }

        if (ReasonProblem(new ReasonRequest(body.Reason)) is { } invalid)
        {
            return invalid;
        }

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
        AssessmentOffer? offer = await database.Offers.SingleOrDefaultAsync(
            x => x.CaseId == caseId && x.OfferId == offerId, cancellationToken);
        if (parent is null || offer is null)
        {
            return Unavailable();
        }

        Assignment? assignment = await database.Assignments.SingleOrDefaultAsync(
            x => x.CaseId == caseId && x.OfferId == offerId, cancellationToken);
        if (Precondition(http, assignment?.RowVersion ?? offer.RowVersion) is { } precondition)
        {
            return precondition;
        }

        if (parent.State != Open)
        {
            return Conflict("case_not_open");
        }
        if (offer.ResolutionOutcome is not null || assignment?.State == Completed)
        {
            return Conflict("assessment_round_final");
        }

        TenantContext actor = Required(tenant);
        DateTimeOffset now = clock.GetUtcNow();
        string reason = body.Reason!.Trim();
        offer.ResolutionOutcome = body.Outcome;
        offer.ResolutionReason = reason;
        offer.ResolvedAt = now;
        offer.ResolvedByAccountId = actor.AccountId;
        if (offer.State == Open)
        {
            offer.State = Revoked;
            offer.RevokedAt = now;
            offer.RevokedByAccountId = actor.AccountId;
            offer.RevocationReason = reason;
        }

        if (assignment is not null)
        {
            if (assignment.State != Revoked)
            {
                assignment.State = Revoked;
                assignment.RevokedAt = now;
                assignment.RevokedByAccountId = actor.AccountId;
                assignment.RevocationReason = reason;
            }

            assignment.UpdatedAt = now;
            database.Entry(assignment).Property(x => x.UpdatedAt).IsModified = true;
        }

        if (!await TrySaveAsync(database, cancellationToken))
        {
            return Stale();
        }

        string eventType = body.Outcome == "Cancelled" ? "AssessmentRoundCancelled" : "AssessmentRoundTerminated";
        await RecordAsync(shared, actor, TenantOperations.ResolveAssessmentRounds.Code, eventType, OfferKind,
            offerId, offer.RowVersion, audit, ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetETag(http, assignment?.RowVersion ?? offer.RowVersion);
        return Results.Ok(ResolutionOf(offer));
    }

    private static RoundResolution ResolutionOf(AssessmentOffer offer) =>
        new(offer.ResolutionOutcome!, offer.ResolutionReason!, offer.ResolvedAt!.Value, offer.ResolvedByAccountId!.Value);
}
