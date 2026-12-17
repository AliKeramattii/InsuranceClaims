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
        return await database.Offers.AnyAsync(x => x.CaseId == caseId, cancellationToken);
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

    private static async Task<IReadOnlyList<string>> ListAsync(AsmDbContext database, Guid caseId, CancellationToken cancellationToken)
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
