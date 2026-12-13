using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Case.Api;

internal static partial class CaseEndpoints
{
    private static async Task<IResult> ReopenAsync(Guid caseId, ReopenCaseInput body, HttpContext http,
        CaseDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IAuditTrail audit,
        IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        string? reason = body.Reason?.Trim();
        if (reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["reason"] = ["Required, maximum 500 characters, without control characters."],
            });
        }

        string operation = TenantOperations.ReopenCases.Code;
        if (http.RequestServices.GetService<IFreshMfaEvidence>() is not { } mfa
            || !await mfa.IsValidAsync(http, operation, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var shared = transaction.GetDbTransaction();
        if (await cases.LockAsync(caseId, shared, cancellationToken) is null)
        {
            return Unavailable();
        }

        CaseRecord? record = await database.CaseRecords.SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (Precondition(record, http) is { } refusal)
        {
            return refusal;
        }
        if (record!.State != "Closed")
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "case_not_closed");
        }

        TenantContext actor = Required(tenant);
        List<CaseVehicle> vehicles = await database.CaseVehicles.AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderBy(x => x.Position).ToListAsync(cancellationToken);
        record.State = Open;
        database.CaseHistory.Add(new CaseHistory
        {
            OwnerTenantId = actor.TenantId,
            CaseId = caseId,
            ChangeId = Guid.NewGuid(),
            ChangeKind = "CaseReopened",
            BeforeState = "Closed",
            AfterState = Open,
            DecisionReason = reason,
            ActorAccountId = actor.AccountId,
            ActingOrganizationId = actor.OrganizationId,
            OccurredAt = clock.GetUtcNow(),
        });

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        await RecordEffectAsync(shared, record, operation, "Case.Reopened", actor, audit, ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetETag(http, VersionOf(record));
        return Results.Ok(ToResponse(record, vehicles));
    }
}

internal sealed record ReopenCaseInput(string? Reason);
