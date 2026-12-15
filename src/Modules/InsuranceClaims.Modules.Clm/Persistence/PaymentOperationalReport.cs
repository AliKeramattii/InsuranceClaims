using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed class PaymentOperationalReport(ClmDbContext database) : IOperationalReportSource
{
    public IReadOnlyList<string> States { get; } = ["Valid", "SuspectedDuplicate", "Discrepancy", "Voided"];

    public Task<IQueryable<OperationalReportFact>> QueryAsync(OperationalReportScope scope, CancellationToken token)
    {
        var versions = database.PaymentVersions.AsNoTracking();
        var payments = database.Payments.AsNoTracking();
        if (scope.Audience == OperationalReportAudience.Platform)
        {
            versions = versions.IgnoreQueryFilters([TenantIsolation.FilterName]);
            payments = payments.IgnoreQueryFilters([TenantIsolation.FilterName]);
        }
        else if (scope.Audience != OperationalReportAudience.Brokerage || scope.OwnerTenantId is null)
        {
            versions = versions.Where(_ => false);
        }
        if (scope.OwnerTenantId is Guid owner)
        {
            versions = versions.Where(x => x.OwnerTenantId == owner);
        }

        IQueryable<ClaimPaymentVersion> current = ClmDbContext.CurrentPaymentVersions(versions);
        if (scope.InsurerOrganizationId is Guid payer)
        {
            current = from version in current
                      join payment in payments on new { version.OwnerTenantId, version.CaseId, version.RequestId, version.PaymentId }
                          equals new { payment.OwnerTenantId, payment.CaseId, payment.RequestId, payment.PaymentId }
                      where payment.PayerOrganizationId == payer
                      select version;
        }
        return Task.FromResult(current.Select(x => new OperationalReportFact
        {
            Id = x.PaymentId, CaseId = x.CaseId, RequestId = x.RequestId, OwnerTenantId = x.OwnerTenantId, State = x.State,
            RecordedAt = x.RecordedAt, PaymentDate = x.PaymentDate,
            ValidAmountRials = x.State == "Valid" ? x.AmountRials : null,
        }));
    }
}
