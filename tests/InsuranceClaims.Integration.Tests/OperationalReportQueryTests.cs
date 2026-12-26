using System.Data.Common;
using InsuranceClaims.Modules.Asm.Assignments;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Case.Cases;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Rpt.Api;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class OperationalReportQueryTests
{
    private const string Offline = "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>A day of a report is a day in Iran, given to the database as a UTC instant.</summary>
    [Fact]
    public void AReportDay_StartsAtMidnightInIran()
    {
        Dictionary<string, string[]> errors = [];

        DateTimeOffset? start = OperationalReportEndpoints.Boundary("2026-12-13", "from", errors);

        Assert.Empty(errors);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 20, 30, 0, TimeSpan.Zero), start);
        Assert.Equal(TimeSpan.Zero, start!.Value.Offset);
        Assert.Null(OperationalReportEndpoints.Boundary("2026-02-30", "from", errors));
        Assert.Single(errors);
    }

    [Theory]
    [InlineData(OperationalReportKind.Cases, OperationalReportAudience.Brokerage, "Closed")]
    [InlineData(OperationalReportKind.Assessments, OperationalReportAudience.Assessor, "Active")]
    [InlineData(OperationalReportKind.Referrals, OperationalReportAudience.Insurer, "Accepted")]
    [InlineData(OperationalReportKind.Payments, OperationalReportAudience.Platform, "Valid")]
    public async Task SqlServerGroupsAndPagesAfterScopeAndFilters(OperationalReportKind kind, OperationalReportAudience audience,
        string state)
    {
        Guid tenantId = Guid.NewGuid();
        Guid insurerId = Guid.NewGuid();
        var proof = new InsurerRelationshipAccess(tenantId, Guid.NewGuid(), Guid.NewGuid());
        var tenant = TestTenant.For(tenantId);
        await using var cases = CaseDbContext.Create(Offline, tenant);
        await using var assessments = AsmDbContext.Create(Offline, tenant);
        await using var claims = ClmDbContext.Create(Offline, tenant);
        IOperationalReportSource source = kind switch
        {
            OperationalReportKind.Cases => new CaseOperationalReport(cases),
            OperationalReportKind.Assessments => new AssessmentOperationalReport(assessments),
            OperationalReportKind.Referrals => new ReferralOperationalReport(claims, new RelationshipProof(proof)),
            OperationalReportKind.Payments => new PaymentOperationalReport(claims),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        var from = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var before = from.AddDays(10);
        var scope = new OperationalReportScope(audience, audience == OperationalReportAudience.Insurer ? null : tenantId,
            audience is OperationalReportAudience.Insurer or OperationalReportAudience.Platform ? insurerId : null,
            audience == OperationalReportAudience.Assessor ? tenant.Context!.AccountId : null, before);
        Guid id = Guid.NewGuid();
        var filtered = OperationalReportEndpoints.Filter(await source.QueryAsync(scope, Cancel), from, before, state, id);
        string totals = OperationalReportEndpoints.Totals(filtered, kind == OperationalReportKind.Payments).ToQueryString();
        string page = OperationalReportEndpoints.Page(filtered, 2, 10).ToQueryString();
        Assert.Contains("GROUP BY", totals);
        Assert.Contains("COUNT_BIG", totals);
        Assert.Contains(state, totals);
        Assert.Contains(id.ToString(), totals, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(id.ToString(), page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("2026-01-01", totals);
        Assert.Contains("2026-01-11", totals);
        Assert.Contains("OFFSET", page);
        Assert.Contains("FETCH NEXT", page);

        if (kind == OperationalReportKind.Referrals)
        {
            Assert.Contains(insurerId.ToString(), totals, StringComparison.OrdinalIgnoreCase);
            Assert.Contains($"{proof.BrokerageTenantId:D}:{proof.RelationshipId:D}:{proof.ProposalVersionId:D}", totals);
            Assert.Contains("NOT EXISTS", totals);
        }
        if (kind == OperationalReportKind.Payments)
        {
            Assert.Contains("SUM(", totals);
            Assert.Contains("NOT EXISTS", totals);
            Assert.Contains("[PayerOrganizationId]", totals);
            Assert.Contains("'Valid'", totals);
        }
    }

    private sealed class RelationshipProof(InsurerRelationshipAccess proof) : IOrganizationRelationshipAuthority
    {
        public Task<IReadOnlyList<InsurerRelationshipAccess>> ListActiveRelationshipsForInsurerAsync(
            Guid insurerOrganizationId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<InsurerRelationshipAccess>>([proof]);

        public Task<IReadOnlyList<RelatedInsurer>> ListActiveInsurersAsync(
            Guid brokerageTenantId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<BrokerageRelationshipAccess>> ListActiveRelationshipsForBrokerageAsync(
            Guid brokerageTenantId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<OrganizationRelationshipEvidence?> LockActiveAsync(Guid brokerageTenantId, Guid insurerOrganizationId,
            DbTransaction transaction, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
