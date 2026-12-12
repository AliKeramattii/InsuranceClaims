using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Asm.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Asm.Assignments;

/// <summary>The tenant condition is the one <see cref="AsmDbContext"/> puts on every query.</summary>
internal sealed class AssignmentAccess(AsmDbContext database) : IAssignmentAccess
{
    public async Task<Guid?> FindActiveCaseAsync(
        Guid assignmentId, Guid accountId, CancellationToken cancellationToken) =>
        await database.Assignments.AsNoTracking()
            .Where(x => x.AssignmentId == assignmentId && x.AcceptedByAccountId == accountId && x.State == "Active")
            .Select(x => (Guid?)x.CaseId)
            .SingleOrDefaultAsync(cancellationToken);
}
