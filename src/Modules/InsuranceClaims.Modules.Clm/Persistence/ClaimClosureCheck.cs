using System.Data.Common;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed class ClaimClosureCheck(ClmDbContext currentDatabase, ICurrentTenant tenant)
    : ICaseClosureCheck, ICaseDuplicateCheck
{
    public async Task<bool> HasHistoryAsync(Guid caseId, DbTransaction transaction, CancellationToken cancellationToken)
    {
        await using ClmDbContext database = ClmDbContext.Create(transaction.Connection!, tenant);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        return await database.Requests.AnyAsync(x => x.CaseId == caseId, cancellationToken);
    }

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
        if (await database.Requests.Where(request => request.CaseId == caseId && request.State != "Cancelled")
            .AnyAsync(request => !database.Dispositions.Any(decision => decision.CaseId == caseId && decision.RequestId == request.RequestId
                && !database.Versions.Any(version => version.CaseId == caseId && version.RequestId == request.RequestId
                    && version.VersionNumber > decision.ClaimVersionNumber)), cancellationToken))
        {
            blockers.Add("claim_disposition_pending");
        }
        if (await database.OpenDiscrepancies(caseId).AnyAsync(cancellationToken))
        {
            blockers.Add("financial_discrepancy_open");
        }
        if (await database.OpenObjections(caseId).AnyAsync(cancellationToken))
        {
            blockers.Add("claim_objection_pending");
        }

        var decisions = database.AmountDecisions.Where(x => x.CaseId == caseId);
        var latestDecisions = decisions.Where(decision => !decisions.Any(later =>
            later.RequestId == decision.RequestId && later.VersionNumber > decision.VersionNumber));
        var currentPayments = database.CurrentPaymentVersions(caseId).Where(x => x.State == "Valid");
        var balances = latestDecisions.Select(decision => new
        {
            Approved = decision.AmountRials,
            Paid = currentPayments.Where(payment => payment.RequestId == decision.RequestId).Sum(payment => payment.AmountRials),
        });
        if (await balances.AnyAsync(balance => balance.Approved > balance.Paid, cancellationToken))
        {
            blockers.Add("payment_outstanding");
        }
        if (await balances.AnyAsync(balance => balance.Approved < balance.Paid, cancellationToken))
        {
            blockers.Add("payment_excess");
        }
        if (await currentPayments.AnyAsync(payment => !decisions.Any(decision => decision.RequestId == payment.RequestId),
            cancellationToken))
        {
            blockers.Add("payment_basis_missing");
        }
        return blockers;
    }
}
