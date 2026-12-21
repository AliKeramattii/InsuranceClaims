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
    public void TrackingRequiresAnIndependentReviewAndFiniteCurrentAuthority()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.False(CaseEndpoints.ValidDecision(new(true, now, null), now));
        Assert.False(CaseEndpoints.ValidDecision(new(true, now, now), now));
        Assert.False(CaseEndpoints.ValidDecision(new(false, now, now.AddDays(1)), now));
        Assert.True(CaseEndpoints.ValidDecision(new(true, now, now.AddDays(1)), now));
        var row = new InsuranceClaims.Modules.Case.Persistence.Representation
        {
            CaseId = Guid.NewGuid(), PartyId = Guid.NewGuid(), DecisionId = Guid.NewGuid(), ApplicantId = Guid.NewGuid(),
            EffectiveFrom = now, ExpiresAt = now.AddHours(1), ReviewedAt = now,
        };
        Assert.False(CaseEndpoints.CanTrack(row, now));
        row.ReviewerId = row.ApplicantId;
        Assert.False(CaseEndpoints.CanTrack(row, now));
        row.ReviewerId = Guid.NewGuid();
        Assert.False(CaseEndpoints.CanTrack(row, now.AddTicks(-1)));
        Assert.True(CaseEndpoints.CanTrack(row, now));
        Assert.False(CaseEndpoints.CanTrack(row, now.AddHours(1)));
        row.RevokedAt = now;
        Assert.False(CaseEndpoints.CanTrack(row, now));
    }

    [Fact]
    public void RetiredValuesCanBePreservedButCannotReplaceOtherValues()
    {
        RegistrationOptions options = new(["Pedestrian"], ["Financial"]);
        Assert.True(CaseEndpoints.ValidCorrection(options, "SingleVehicle", "Both", "SingleVehicle", "Financial"));
        Assert.False(CaseEndpoints.ValidCorrection(options, "Pedestrian", "Both", "SingleVehicle", "Both"));
        Assert.False(CaseEndpoints.ValidCorrection(options, "Pedestrian", "Financial", "Pedestrian", "Both"));
    }

    [Fact]
    public void IntakePagesRejectInvalidScopesAndOverflow()
    {
        Assert.True(new CaseEndpoints.IntakeQuery(0, 100, null, "DestinationReview").Valid);
        Assert.False(new CaseEndpoints.IntakeQuery(int.MaxValue, 1, null, null).Valid);
        Assert.False(new CaseEndpoints.IntakeQuery(0, 101, null, null).Valid);
        Assert.False(new CaseEndpoints.IntakeQuery(0, 1, Guid.Empty, null).Valid);
        Assert.False(new CaseEndpoints.IntakeQuery(0, 1, null, "Registered").Valid);
    }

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
