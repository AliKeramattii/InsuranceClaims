using System.Data.Common;
using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Asm.Assignments;

/// <summary>The tenant condition is the one <see cref="AsmDbContext"/> puts on every query.</summary>
internal sealed class AssignmentAccess(AsmDbContext database, ICurrentTenant tenant) : IAssignmentAccess
{
    public async Task<Guid?> FindActiveCaseAsync(
        Guid assignmentId, Guid accountId, CancellationToken cancellationToken, DbTransaction? transaction = null)
    {
        await using AsmDbContext? shared = transaction is null ? null : AsmDbContext.Create(transaction.Connection!, tenant);
        if (shared is not null)
        {
            await shared.Database.UseTransactionAsync(transaction!, cancellationToken);
        }
        return await (shared ?? database).Assignments.AsNoTracking()
            .Where(x => x.AssignmentId == assignmentId && x.AcceptedByAccountId == accountId && x.State == "Active")
            .Select(x => (Guid?)x.CaseId)
            .SingleOrDefaultAsync(cancellationToken);
    }
}
