using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;

namespace InsuranceClaims.Modules.Asm.Api;

internal static partial class AssessmentEndpoints
{
    private static async Task<IResult> UpdateProgressAsync(
        Guid assignmentId,
        AssignmentProgressInput body,
        HttpContext http,
        ICaseDirectory cases,
        AsmDbContext database,
        ICurrentTenant tenant,
        IAssessorEligibility eligibility,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (body.State is not (Assignment.InProgress or Assignment.AwaitingDocuments))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["state"] = ["Must be InProgress or AwaitingDocuments."],
            });
        }

        Assignment? assignment = await OwnAsync(database, assignmentId, tenant, cancellationToken);
        if (assignment is null)
        {
            return Unavailable();
        }

        if (await WorkProblemAsync(assignment, http, cases, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        string? eventType = (assignment.ProgressState, body.State) switch
        {
            (Assignment.Assigned, Assignment.InProgress) => "AssessmentStarted",
            (Assignment.InProgress, Assignment.AwaitingDocuments) => "AssessmentDocumentWaitRecorded",
            (Assignment.AwaitingDocuments, Assignment.InProgress) => "AssessmentResumed",
            _ => null,
        };
        if (eventType is null)
        {
            return Conflict("invalid_assessment_progress");
        }

        if ((assignment.ProgressState != Assignment.Assigned || body.Reason is not null)
            && ReasonProblem(new ReasonRequest(body.Reason)) is { } invalid)
        {
            return invalid;
        }

        TenantContext actor = Required(tenant);
        DateTimeOffset now = clock.GetUtcNow();
        RecordProgress(database, assignment, body.State, body.Reason?.Trim(), actor.AccountId, now);
        return await CommitReportAsync(assignment, eventType, eventType, http, cases, database,
            actor, ledger, audit, now, forAssessor: true, cancellationToken, eligibility);
    }

    private static void RecordProgress(AsmDbContext database, Assignment assignment, string nextState,
        string? reason, Guid actorAccountId, DateTimeOffset now)
    {
        database.AssignmentProgressChanges.Add(new AssignmentProgressChange
        {
            OwnerTenantId = assignment.OwnerTenantId,
            CaseId = assignment.CaseId,
            AssignmentId = assignment.AssignmentId,
            ChangeId = Guid.NewGuid(),
            BeforeState = assignment.ProgressState,
            AfterState = nextState,
            Reason = reason,
            ActorAccountId = actorAccountId,
            OccurredAt = now,
        });
        assignment.ProgressState = nextState;
    }
}
