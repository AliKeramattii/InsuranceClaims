using System.Data.Common;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Asm.Persistence;

internal sealed class AssessmentClosureCheck(AsmDbContext currentDatabase, ICurrentTenant tenant)
    : ICaseClosureCheck, ICaseDuplicateCheck
{
    public async Task<bool> HasHistoryAsync(Guid caseId, DbTransaction transaction, CancellationToken cancellationToken)
    {
        await using AsmDbContext database = AsmDbContext.Create(transaction.Connection!, tenant);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        return await database.Offers.AnyAsync(x => x.CaseId == caseId, cancellationToken)
            || await database.BodilyEvents.AnyAsync(x => x.CaseId == caseId, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListBlockersAsync(Guid caseId, CancellationToken cancellationToken,
        DbTransaction? transaction = null)
    {
        await using AsmDbContext? locked = transaction is null ? null : AsmDbContext.Create(transaction.Connection!, tenant);
        if (locked is not null)
        {
            await locked.Database.UseTransactionAsync(transaction!, cancellationToken);
        }
        return await ListAsync(locked ?? currentDatabase, caseId, cancellationToken);
    }

    internal static async Task<bool> UnresolvedBodilyAsync(AsmDbContext database, Guid caseId, CancellationToken token) =>
        await database.BodilyEvents.Where(x => x.CaseId == caseId && x.Action != "Decline").OrderByDescending(x => x.Sequence)
            .Select(x => x.State).FirstOrDefaultAsync(token) is not (null or "Approved" or "Terminated");

    private static async Task<IReadOnlyList<string>> ListAsync(AsmDbContext database, Guid caseId, CancellationToken cancellationToken)
    {
        if (await UnresolvedBodilyAsync(database, caseId, cancellationToken)) return ["assessment_round_unresolved"];
        return await FinancialBlockersAsync(database, caseId, cancellationToken);
    }

    internal static async Task<IReadOnlyList<string>> FinancialBlockersAsync(AsmDbContext database,
        Guid caseId, CancellationToken cancellationToken)
    {
        bool active = await database.Assignments.AnyAsync(x => x.CaseId == caseId
            && (x.State == "Active" || x.State == "Submitted"), cancellationToken);
        if (active)
        {
            return ["assessment_round_unresolved"];
        }

        var latest = await database.Offers.Where(x => x.CaseId == caseId)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.OfferId)
            .Select(x => new { x.OfferId, x.ResolutionOutcome }).FirstOrDefaultAsync(cancellationToken);
        if (latest is null || latest.ResolutionOutcome is not null)
        {
            return [];
        }

        bool approved = await database.Assignments.AnyAsync(x => x.CaseId == caseId && x.OfferId == latest.OfferId
            && x.State == "Completed", cancellationToken);
        return approved ? [] : ["assessment_round_unresolved"];
    }
}
