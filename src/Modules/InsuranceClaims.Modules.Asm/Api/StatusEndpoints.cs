using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Asm.Api;

/// <summary>Where the assessment of a case stands and who acts next. Nothing else, so reading it discloses no report.</summary>
internal sealed record AssessmentStatusResponse(string Status, string Turn);

internal static partial class AssessmentEndpoints
{
    private const string TurnYou = "You";
    private const string TurnBroker = "Broker";
    private const string TurnAssessor = "Assessor";
    private const string TurnNone = "None";

    /// <summary>
    /// The permission and tenant rule of <see cref="GetCaseAssessmentAsync"/>. No report version is read here, so
    /// there is no disclosure to audit. "You" is said only to a caller who holds the permission of the next action.
    /// </summary>
    private static async Task<IResult> GetAssessmentStatusAsync(
        Guid caseId, HttpContext http, ICaseDirectory cases, AsmDbContext database,
        IAuthorizationService authorization, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (await cases.FindForAssessmentAsync(caseId, cancellationToken) is not { } view)
        {
            return Unavailable();
        }

        (string status, TenantOperation? next) = view switch
        {
            { ReviewConfirmed: false } => ("NotReady", null),
            { LossKind: "Bodily" } => ("BodilyOnly", null),
            _ => await FinancialStatusAsync(database, caseId, clock.GetUtcNow(), cancellationToken),
        };

        string turn = TurnNone;
        if (view.State == Open)
        {
            if (next is not null)
            {
                turn = (await authorization.AuthorizeAsync(http.User, http, new TenantPermissionRequirement(next))).Succeeded
                    ? TurnYou : TurnBroker;
            }
            else if (status is "Offered" or "Accepted" or Assignment.InProgress or Assignment.AwaitingDocuments)
            {
                turn = TurnAssessor;
            }
        }

        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new AssessmentStatusResponse(status, turn));
    }

    /// <summary>The status of the financial assessment, and the operation that moves it on when the brokerage must.</summary>
    private static async Task<(string Status, TenantOperation? Next)> FinancialStatusAsync(
        AsmDbContext database, Guid caseId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var assignments = await database.Assignments.AsNoTracking().Where(x => x.CaseId == caseId)
            .Select(x => new { x.OfferId, x.State, x.ProgressState }).ToListAsync(cancellationToken);
        if (assignments.Find(x => x.State == Active) is { } active)
        {
            return (active.ProgressState == Assignment.Assigned ? "Accepted" : active.ProgressState, null);
        }

        if (assignments.Exists(x => x.State == Submitted))
        {
            return ("ReportSubmitted", TenantOperations.ReviewReports);
        }

        var latest = await database.Offers.AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.OfferId)
            .Select(x => new { x.OfferId, x.State, x.ExpiresAt, x.ResolutionOutcome }).FirstOrDefaultAsync(cancellationToken);
        if (latest is { State: Open } && now < latest.ExpiresAt)
        {
            return ("Offered", null);
        }

        // An approved report stands until a new round begins; a reassessment round that ended without one is still owed.
        bool approved = assignments.Exists(x => x.State == Completed);
        if (approved && (latest?.ResolutionOutcome is not null
            || assignments.Exists(x => x.State == Completed && x.OfferId == latest?.OfferId)))
        {
            return ("ReportApproved", null);
        }

        return latest is null || latest.ResolutionOutcome is not null
            ? ("NotOffered", TenantOperations.ManageAssessmentOffers)
            : ("OfferEnded", approved ? TenantOperations.OfferReassessment : TenantOperations.ManageAssessmentOffers);
    }
}
