using System.Data.Common;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed class ClaimClosureCheck(ClmDbContext currentDatabase, ICurrentTenant tenant) : ICaseClosureCheck
{
    public async Task<IReadOnlyList<string>> ListBlockersAsync(Guid caseId, CancellationToken cancellationToken,
        DbTransaction? transaction = null)
    {
        await using ClmDbContext? locked = transaction is null ? null : ClmDbContext.Create(transaction.Connection!, tenant);
        if (locked is not null)
        {
            await locked.Database.UseTransactionAsync(transaction!, cancellationToken);
        }
        ClmDbContext database = locked ?? currentDatabase;
        List<string> blockers = [];
        if (await database.Requests.AnyAsync(x => x.CaseId == caseId && x.State != "Cancelled", cancellationToken))
        {
            blockers.Add("claim_disposition_pending");
        }
        if (await database.PaymentDiscrepancies.AnyAsync(x => x.CaseId == caseId && x.State == "Open", cancellationToken))
        {
            blockers.Add("financial_discrepancy_open");
        }
        if (await database.Objections.Where(objection => objection.CaseId == caseId)
            .AnyAsync(objection => !database.ObjectionReviews
                .Where(review => review.ReferralId == objection.ReferralId && review.ObjectionId == objection.ObjectionId)
                .OrderByDescending(review => review.Sequence)
                .Take(1).Any(review => review.State == "Invalid" || review.State == "Resolved"), cancellationToken))
        {
            blockers.Add("claim_objection_pending");
        }

        var decisions = database.AmountDecisions.Where(x => x.CaseId == caseId);
        var currentPayments = database.CurrentPaymentVersions(caseId).Where(x => x.State == "Valid");
        bool outstanding = await decisions.Where(decision => !decisions.Any(later =>
                later.RequestId == decision.RequestId && later.VersionNumber > decision.VersionNumber))
            .AnyAsync(decision => decision.AmountRials > currentPayments.Where(x => x.RequestId == decision.RequestId)
                .Sum(x => x.AmountRials), cancellationToken);
        if (outstanding)
        {
            blockers.Add("payment_outstanding");
        }
        return blockers;
    }
}
