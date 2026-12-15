using InsuranceClaims.Modules.Clm.Api;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed class ReferralOperationalReport(ClmDbContext database, IOrganizationRelationshipAuthority relationships)
    : IOperationalReportSource
{
    public IReadOnlyList<string> States { get; } =
        ["Submitted", "UnderReview", "Accepted", "RequiresCorrection", "AwaitingReassessment", "CorrectableRejection", "FinalRejection"];

    public async Task<IQueryable<OperationalReportFact>> QueryAsync(OperationalReportScope scope, CancellationToken token)
    {
        var referrals = database.Referrals.AsNoTracking();
        var events = database.ReviewEvents.AsNoTracking();
        switch (scope.Audience)
        {
            case OperationalReportAudience.Platform:
                referrals = referrals.IgnoreQueryFilters([TenantIsolation.FilterName]);
                events = events.IgnoreQueryFilters([TenantIsolation.FilterName]);
                if (scope.InsurerOrganizationId is Guid destination)
                {
                    referrals = referrals.Where(x => x.InsurerOrganizationId == destination);
                }
                break;
            case OperationalReportAudience.Insurer when scope.InsurerOrganizationId is Guid insurer:
                var active = await relationships.ListActiveRelationshipsForInsurerAsync(insurer, token);
                referrals = InsurerReferralEndpoints.Visible(database, insurer, active);
                events = events.IgnoreQueryFilters([TenantIsolation.FilterName]);
                break;
            case OperationalReportAudience.Brokerage when scope.OwnerTenantId is not null:
                break;
            default:
                referrals = referrals.Where(_ => false);
                break;
        }
        if (scope.OwnerTenantId is Guid owner)
        {
            referrals = referrals.Where(x => x.OwnerTenantId == owner);
        }

        var latest = referrals.Where(x => !referrals.Any(later => later.OwnerTenantId == x.OwnerTenantId
            && later.CaseId == x.CaseId && later.RequestId == x.RequestId && later.ClaimVersionNumber > x.ClaimVersionNumber));
        var currentReviews = events.Where(review => !events.Any(later => later.OwnerTenantId == review.OwnerTenantId
            && later.ReferralId == review.ReferralId && later.Sequence > review.Sequence));
        return from referral in latest
            join review in currentReviews on new { referral.OwnerTenantId, referral.ReferralId }
                equals new { review.OwnerTenantId, review.ReferralId } into reviewed
            from review in reviewed.DefaultIfEmpty()
            select new OperationalReportFact
            {
                Id = referral.ReferralId, OwnerTenantId = referral.OwnerTenantId, CaseId = referral.CaseId,
                RequestId = referral.RequestId, RecordedAt = referral.SubmittedAt,
                State = review == null ? "Submitted" : review.Outcome,
            };
    }
}
