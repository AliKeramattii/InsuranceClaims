using System.Text.Json;
using InsuranceClaims.Host.Messaging;
using InsuranceClaims.Modules.Case.Api;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Tenancy;
using InsuranceClaims.Modules.Rpt.Api;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class IntakeTests
{
    [Fact]
    public void NewPrivilegesAreExplicitAndRoleBound()
    {
        Assert.True(DelegationPermissions.AllowsExecution(new(RoleTypes.Broker, "Intake.Decide", "Intake")));
        Assert.False(DelegationPermissions.AllowsExecution(new(RoleTypes.Operator, "Intake.Decide", "Intake")));
        Assert.True(DelegationPermissions.AllowsExecution(new(RoleTypes.InsuranceClaimsOperator, "Intake.Submit", "Intake")));
        Assert.False(DelegationPermissions.AllowsExecution(new(RoleTypes.Broker, "Intake.Submit", "Intake")));
        Assert.True(DelegationPermissions.AllowsExecution(new(RoleTypes.BrokerageAdmin, "Catalog.Select", "Catalog")));
    }

    [Fact]
    public void OnlyPendingOrFlaggedIntakesCanBeDecided()
    {
        foreach (var outcome in new[] { "Accepted", "Rejected", "DestinationReview" })
        {
            Assert.True(CaseEndpoints.AllowedDecision("Pending", outcome));
            Assert.Equal(outcome != "DestinationReview", CaseEndpoints.AllowedDecision("DestinationReview", outcome));
            foreach (var state in new[] { "Registered", "Rejected", "Accepted", "Unknown" })
                Assert.False(CaseEndpoints.AllowedDecision(state, outcome));
        }
        Assert.False(CaseEndpoints.AllowedDecision("Pending", "Registered"));
    }

    [Fact]
    public void RegistrationRejectsUntrustedScopeAndIncompleteFacts()
    {
        Assert.Throws<JsonException>(() =>
            JsonSerializer.Deserialize<RegistrationInput>("""{"Facts":{},"tenantId":"untrusted"}"""));
        var now = DateTimeOffset.UtcNow;
        var facts = new AccidentFactsRequest("TwoVehicle", "Financial", now, "test", "09000000000",
            [new("A"), new("B")]);
        Assert.Empty(CaseEndpoints.IntakeErrors(new(facts), now));
        Assert.NotEmpty(CaseEndpoints.IntakeErrors(new(facts with { AccidentOccurredAt = now.AddSeconds(1) }), now));
        Assert.NotEmpty(CaseEndpoints.IntakeErrors(new(facts with { Vehicles = [new("A")] }), now));
        Assert.NotEmpty(CaseEndpoints.IntakeErrors(new(facts with { RegistrantMobile = null }), now));
        Assert.NotEmpty(CaseEndpoints.IntakeErrors(new(facts with { AccidentKind = "Other" }), now));
    }

    [Fact]
    public void DocumentReviewCannotReachAnotherSubmitterOrReplacementGrant()
    {
        AudienceGrant grant = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        ReviewedResponse row = new(grant.CaseId, grant.PartyId, grant.GrantId, grant.AccountId, Guid.NewGuid());
        Assert.Equal(row, Assert.Single(PersonalNoticePolicy.Reviewed([grant], [row,
            row with { AccountId = Guid.NewGuid() }, row with { GrantId = Guid.NewGuid() },
            row with { PartyId = Guid.NewGuid() }, row with { CaseId = Guid.NewGuid() }])));
    }

    [Fact]
    public void ExportSizeCheckUsesBothBoundariesAndTheFullCount()
    {
        var start = DateTimeOffset.UnixEpoch;
        var end = start.AddDays(31);
        Assert.True(OperationalReportEndpoints.WithinExportLimits(start, end, 1000));
        Assert.False(OperationalReportEndpoints.WithinExportLimits(start, end, 1001));
        Assert.False(OperationalReportEndpoints.WithinExportLimits(start, end.AddDays(1), 1));
        Assert.False(OperationalReportEndpoints.WithinExportLimits(null, end, 1));
        Assert.False(OperationalReportEndpoints.WithinExportLimits(start, null, 1));
        Assert.False(OperationalReportEndpoints.WithinExportLimits(end, start, 1));
    }
}
