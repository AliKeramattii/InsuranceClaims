using InsuranceClaims.Modules.Case.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Asm.Persistence;

internal sealed class AssessmentClosureCheck(AsmDbContext database) : ICaseClosureCheck
{
    public async Task<IReadOnlyList<string>> ListBlockersAsync(Guid caseId, CancellationToken cancellationToken)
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
