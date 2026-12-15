using InsuranceClaims.Modules.Case.Api;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Case.Cases;

internal sealed class CaseOperationalReport(CaseDbContext database) : IOperationalReportSource
{
    public IReadOnlyList<string> States => CaseEndpoints.States;

    public Task<IQueryable<OperationalReportFact>> QueryAsync(OperationalReportScope scope, CancellationToken token)
    {
        var cases = CaseEndpoints.Filtered(database, state: null, reviewReadiness: null);
        if (scope.Audience == OperationalReportAudience.Platform)
        {
            cases = cases.IgnoreQueryFilters([TenantIsolation.FilterName]);
        }
        else if (scope.Audience != OperationalReportAudience.Brokerage || scope.OwnerTenantId is null)
        {
            cases = cases.Where(_ => false);
        }
        if (scope.OwnerTenantId is Guid owner)
        {
            cases = cases.Where(x => x.OwnerTenantId == owner);
        }
        return Task.FromResult(cases.Select(x => new OperationalReportFact
        {
            Id = x.CaseId, CaseId = x.CaseId, RequestId = null, OwnerTenantId = x.OwnerTenantId,
            State = x.State, RecordedAt = x.CreatedAt,
        }));
    }
}
