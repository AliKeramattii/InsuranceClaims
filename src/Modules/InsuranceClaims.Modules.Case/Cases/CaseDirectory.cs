using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Case.Cases;

/// <summary>The tenant condition is the one <see cref="CaseDbContext"/> puts on every query.</summary>
internal sealed class CaseDirectory(CaseDbContext database) : ICaseDirectory
{
    public async Task<CaseStatus?> FindAsync(Guid caseId, CancellationToken cancellationToken)
    {
        string? state = await database.CaseRecords.AsNoTracking()
            .Where(x => x.CaseId == caseId)
            .Select(x => x.State)
            .SingleOrDefaultAsync(cancellationToken);
        return state is null ? null : new CaseStatus(state == "Draft", state);
    }

    public async Task<AssessmentCaseView?> FindForAssessmentAsync(
        Guid caseId, CancellationToken cancellationToken)
    {
        CaseRecord? record = await database.CaseRecords.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (record is null)
        {
            return null;
        }

        bool confirmed = await database.CaseReviews.AnyAsync(x => x.CaseId == caseId, cancellationToken);
        List<string> models = await database.CaseVehicles.AsNoTracking()
            .Where(x => x.CaseId == caseId).OrderBy(x => x.Position).Select(x => x.VehicleModel)
            .ToListAsync(cancellationToken);
        return new AssessmentCaseView(
            record.State, confirmed, record.AccidentKind, record.LossKind, record.AccidentOccurredAt,
            record.ManualAddress, models);
    }

    public async Task<bool> AreAllPartiesAsync(
        Guid caseId, IReadOnlyCollection<Guid> partyIds, CancellationToken cancellationToken)
    {
        Guid[] wanted = [.. partyIds.Distinct()];
        return await database.CaseParties.CountAsync(
            x => x.CaseId == caseId && wanted.Contains(x.PartyId), cancellationToken) == wanted.Length;
    }
}
