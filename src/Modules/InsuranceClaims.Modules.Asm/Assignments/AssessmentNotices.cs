using System.Data.Common;
using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Asm.Assignments;

internal sealed class AssessmentNotices(AsmDbContext current, ICaseAudience cases, TimeProvider clock) : IAssessmentNotices
{
    public async Task<Guid[]> VisibleAsync(string eventType, Guid tenantId, Guid accountId, bool office, Guid? source,
        DbTransaction? transaction, CancellationToken token)
    {
        await using var joined = transaction == null ? null : AsmDbContext.Create(transaction.Connection!);
        if (joined != null) await joined.Database.UseTransactionAsync(transaction!, token);
        var db = joined ?? current;
        // The worker runs without a session. Every source and exclusion is scoped to the approved event tenant.
        if (eventType == "AssessmentOffer.Created")
        {
            var now = clock.GetUtcNow();
            var declined = db.Declines.IgnoreQueryFilters([TenantIsolation.FilterName])
                .Where(x => x.OwnerTenantId == tenantId && x.AccountId == accountId);
            var offers = await db.Offers.IgnoreQueryFilters([TenantIsolation.FilterName])
                .Where(x => x.OwnerTenantId == tenantId && x.State == "Open" && x.ExpiresAt > now
                    && (source == null || x.OfferId == source)
                    && !declined.Any(d => d.OfferId == x.OfferId && d.CaseId == x.CaseId))
                .Select(x => new { x.OfferId, x.CaseId }).ToArrayAsync(token);
            var active = await cases.EligibleCasesAsync(tenantId, null, offers.Select(x => x.CaseId).Distinct().ToArray(),
                transaction, token);
            return offers.Where(x => active.Contains(x.CaseId)).Select(x => x.OfferId).ToArray();
        }

        var assignments = db.Assignments.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(x => x.OwnerTenantId == tenantId && (source == null || x.AssignmentId == source));
        if (eventType == "Report.Submitted" && office)
            return await assignments.Where(x => x.State == "Submitted").Select(x => x.AssignmentId).ToArrayAsync(token);
        if (eventType == "Assignment.Created" || (eventType == "Report.CorrectionRequested" && !office))
            return await assignments.Where(x => x.State == "Active" && (office || x.AcceptedByAccountId == accountId))
                .Select(x => x.AssignmentId).ToArrayAsync(token);
        return [];
    }
}
