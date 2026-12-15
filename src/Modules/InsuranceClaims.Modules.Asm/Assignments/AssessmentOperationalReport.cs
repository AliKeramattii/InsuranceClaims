using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Asm.Assignments;

internal sealed class AssessmentOperationalReport(AsmDbContext database) : IOperationalReportSource
{
    public IReadOnlyList<string> States { get; } =
        ["Open", "Accepted", "Expired", "Revoked", "Active", "Submitted", "Completed", "Cancelled", "Terminated"];

    public Task<IQueryable<OperationalReportFact>> QueryAsync(OperationalReportScope scope, CancellationToken token)
    {
        var offers = database.Offers.AsNoTracking();
        var assignments = database.Assignments.AsNoTracking();
        if (scope.Audience == OperationalReportAudience.Platform)
        {
            offers = offers.IgnoreQueryFilters([TenantIsolation.FilterName]);
            assignments = assignments.IgnoreQueryFilters([TenantIsolation.FilterName]);
        }
        else if (scope.OwnerTenantId is null
            || scope.Audience is not (OperationalReportAudience.Brokerage or OperationalReportAudience.Assessor))
        {
            offers = offers.Where(_ => false);
        }
        if (scope.OwnerTenantId is Guid owner)
        {
            offers = offers.Where(x => x.OwnerTenantId == owner);
        }

        bool assessor = scope.Audience == OperationalReportAudience.Assessor;
        Guid? account = scope.AssessorAccountId;
        DateTimeOffset asOf = scope.AsOf;
        var rows =
            from offer in offers
            join assignment in assignments
                on new { offer.OwnerTenantId, offer.CaseId, offer.OfferId }
                equals new { assignment.OwnerTenantId, assignment.CaseId, assignment.OfferId } into allocated
            from assignment in allocated.DefaultIfEmpty()
            where !assessor || (account != null && assignment != null
                && assignment.AcceptedByAccountId == account && assignment.State == "Active")
            select new OperationalReportFact
            {
                Id = assessor ? assignment!.AssignmentId : offer.OfferId,
                CaseId = offer.CaseId,
                RequestId = null,
                OwnerTenantId = offer.OwnerTenantId,
                State = offer.ResolutionOutcome ?? (assignment != null ? assignment.State
                    : (offer.State == "Open" && offer.ExpiresAt <= asOf ? "Expired" : offer.State)),
                RecordedAt = offer.CreatedAt,
            };
        return Task.FromResult(rows);
    }
}
