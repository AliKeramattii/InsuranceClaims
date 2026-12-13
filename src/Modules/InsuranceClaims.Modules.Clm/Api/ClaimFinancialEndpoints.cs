using System.Data;
using System.Globalization;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private static async Task<IResult> GetFinancialSummaryAsync(Guid caseId, Guid requestId, HttpContext http,
        ClmDbContext database, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken cancellationToken)
    {
        ClaimFinancialSummary summary;
        await using (var transaction = await database.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken))
        {
            if (!await database.Requests.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken))
            {
                return Unavailable();
            }

            decimal? approved = await database.AmountDecisions
                .Where(x => x.CaseId == caseId && x.RequestId == requestId)
                .OrderByDescending(x => x.VersionNumber)
                .Select(x => (decimal?)x.AmountRials).FirstOrDefaultAsync(cancellationToken);

            decimal paid = await CurrentPaymentVersions(database, caseId, requestId)
                .Where(version => version.State == "Valid")
                .SumAsync(x => x.AmountRials, cancellationToken);

            summary = ClaimFinancialSummary.FromTotals(approved, paid);
            await transaction.CommitAsync(cancellationToken);
        }

        await AuditFinancialReadAsync(audit, Tenant(tenant), requestId, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(summary);
    }

    private static IQueryable<ClaimPaymentVersion> CurrentPaymentVersions(ClmDbContext database, Guid caseId, Guid requestId)
    {
        var claimVersions = database.PaymentVersions.Where(x => x.CaseId == caseId && x.RequestId == requestId);
        return claimVersions.Where(version => !claimVersions.Any(later => later.PaymentId == version.PaymentId
            && later.VersionNumber > version.VersionNumber));
    }

    private static Task AuditFinancialReadAsync(IDisclosureAudit audit, TenantContext actor, Guid requestId,
        CancellationToken cancellationToken) =>
        audit.RecordDisclosureAsync(new AuditEffect(TenantOperations.ReadClaimFinancials.Code,
            actor.AccountId, actor.TenantId, actor.OrganizationId, ResourceKind, requestId)
        {
            AuditKind = "SensitiveAccess",
        }, cancellationToken);
}

internal sealed record ClaimFinancialSummary(string? ApprovedAmountRials, string PaidAmountRials,
    string? BalanceRials, string? OutstandingRials, string? OverpaymentRials)
{
    internal static ClaimFinancialSummary FromTotals(decimal? approved, decimal paid)
    {
        if (approved is not { } amount)
        {
            return new(null, Rials(paid), null, null, null);
        }

        decimal balance = amount - paid;
        return new(Rials(amount), Rials(paid), Rials(balance), Rials(Math.Max(balance, 0)),
            Rials(Math.Max(-balance, 0)));
    }

    internal static string Rials(decimal amount) => amount.ToString("0", CultureInfo.InvariantCulture);
}
