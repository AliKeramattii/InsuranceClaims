using System.Data.Common;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Case.Cases;

/// <summary>The tenant condition is the one <see cref="CaseDbContext"/> puts on every query.</summary>
internal sealed class CaseDirectory(CaseDbContext database, ICurrentTenant tenant) : ICaseDirectory
{
    public async Task<CaseStatus?> FindAsync(Guid caseId, CancellationToken cancellationToken)
    {
        return await database.CaseRecords.AsNoTracking()
            .Where(x => x.CaseId == caseId)
            .Select(x => new CaseStatus(x.State == "Draft", x.State) { LossKind = x.LossKind })
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<CaseStatus?> LockAsync(Guid caseId, DbTransaction transaction, CancellationToken cancellationToken) =>
        tenant.Context is { } actor
            ? LockAuthorizedAsync(actor.TenantId, caseId, transaction, cancellationToken)
            : Task.FromResult<CaseStatus?>(null);

    public async Task<CaseStatus?> LockAuthorizedAsync(Guid ownerTenantId, Guid caseId, DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        DbConnection connection = transaction.Connection ?? throw new InvalidOperationException("The operation needs an active transaction.");
        await using CaseDbContext locked = CaseDbContext.Create(connection, tenant);
        await locked.Database.UseTransactionAsync(transaction, cancellationToken);
        return await locked.CaseRecords
            .FromSql($"SELECT * FROM dbo.Case_CaseRecord WITH (UPDLOCK) WHERE OwnerTenantId = {ownerTenantId} AND CaseId = {caseId}")
            .IgnoreQueryFilters([TenantIsolation.FilterName])
            .AsNoTracking()
            .Select(x => new CaseStatus(x.State == "Draft", x.State) { LossKind = x.LossKind })
            .SingleOrDefaultAsync(cancellationToken);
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

    public Task<bool> HasPolicySlotAsync(Guid caseId, CasePolicySlot slot, CancellationToken cancellationToken) =>
        database.CaseInsurancePolicies.AnyAsync(x => x.CaseId == caseId
            && x.Side == slot.Side && x.Coverage == slot.Coverage, cancellationToken);
}
