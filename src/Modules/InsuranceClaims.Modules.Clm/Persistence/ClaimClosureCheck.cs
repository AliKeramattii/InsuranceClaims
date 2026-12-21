using System.Data.Common;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed class ClaimClosureCheck(ClmDbContext currentDatabase, ICurrentTenant tenant)
    : ICaseClosureCheck, ICaseDuplicateCheck, ICaseClosureFinancialSnapshot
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

        var latestDecisions = database.CurrentAmountDecisions(caseId);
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
        if (await currentPayments.AnyAsync(payment => !latestDecisions.Any(decision => decision.RequestId == payment.RequestId),
            cancellationToken))
        {
            blockers.Add("payment_basis_missing");
        }
        if (await database.PaymentsNeedingBasisReview(caseId).AnyAsync(cancellationToken)
            || await database.UnsettledShares(caseId).AnyAsync(cancellationToken))
        {
            blockers.Add("payment_basis_review_required");
        }
        return blockers;
    }

    public async Task<CaseClosureFinancialSnapshot> ReadAsync(Guid caseId, DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using ClmDbContext database = ClmDbContext.Create(transaction.Connection!, tenant);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        var approvals = database.CurrentAmountDecisions(caseId);
        var claims = await (
            from request in database.Requests
            join version in database.Versions
                on new { request.OwnerTenantId, request.CaseId, request.RequestId }
                equals new { version.OwnerTenantId, version.CaseId, version.RequestId }
            where request.CaseId == caseId && !database.Versions.Any(later => later.CaseId == caseId
                && later.RequestId == version.RequestId && later.VersionNumber > version.VersionNumber)
            orderby request.RequestId
            select new CaseClosureClaimVersion(request.RequestId, version.VersionNumber, request.State,
                database.Dispositions.Where(x => x.CaseId == caseId && x.RequestId == request.RequestId
                    && x.ClaimVersionNumber == version.VersionNumber).Select(x => x.Outcome).FirstOrDefault(),
                approvals.Where(x => x.RequestId == request.RequestId).Select(x => (int?)x.VersionNumber).FirstOrDefault()))
            .ToListAsync(cancellationToken);
        var payments = await database.CurrentPaymentVersions(caseId).OrderBy(x => x.RequestId).ThenBy(x => x.PaymentId)
            .Select(x => new CaseClosurePaymentVersion(x.RequestId, x.PaymentId, x.VersionNumber, x.State))
            .ToListAsync(cancellationToken);
        return new(claims, payments);
    }
}
