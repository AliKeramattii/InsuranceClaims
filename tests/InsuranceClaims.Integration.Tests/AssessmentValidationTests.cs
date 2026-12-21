using InsuranceClaims.Modules.Asm.Api;
using Xunit;
using InsuranceClaims.Modules.Asm.Persistence;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Checks on the report draft that need no database server.</summary>
public sealed class AssessmentValidationTests
{
    [Fact]
    public void BodilyAuthorityIsBoundToRoundOwnerStageAndDeadline()
    {
        var now = DateTimeOffset.UtcNow;
        var specialist = Guid.NewGuid();
        var other = Guid.NewGuid();
        string? Next(string state, string action, Guid actor, int hours = 0) =>
            AssessmentEndpoints.NextBodilyState(new BodilyEvent
            {
                State = state, Action = "Test", AssessorId = state == "Offered" ? null : specialist, RecordedAt = now,
            }, action, actor, now.AddHours(hours));
        Assert.Equal("Assigned", Next("Offered", "Accept", specialist, 23));
        Assert.Null(Next("Offered", "Accept", specialist, 24));
        Assert.Equal("Declined", Next("Offered", "Decline", specialist, 23));
        Assert.Null(Next("Offered", "Decline", specialist, 24));
        Assert.Null(Next("Assigned", "Decline", specialist));
        Assert.Null(Next("Submitted", "Terminate", specialist));
        Assert.Equal("Terminated", Next("Submitted", "Terminate", other));
        Assert.Null(Next("Approved", "Terminate", other));
        Assert.Null(Next("InProgress", "Assign", other));
        Assert.Equal("Assigned", AssessmentEndpoints.NextBodilyState(new BodilyEvent { Action = "Approve", State = "Approved" },
            "Assign", other, now, true));
        Assert.Null(Next("Revoked", "Accept", specialist));
        var revoked = new BodilyEvent { State = "Revoked", Action = "Revoke" };
        Assert.Null(AssessmentEndpoints.NextBodilyState(revoked, "Offer", other, now, true));
        Assert.Null(AssessmentEndpoints.NextBodilyState(revoked, "Reassess", other, now, false));
        Assert.Equal("Offered", AssessmentEndpoints.NextBodilyState(revoked, "Reassess", other, now, true));
        Assert.Null(Next("Assigned", "Start", other));
        Assert.Equal("InProgress", Next("Assigned", "Start", specialist));
        Assert.Equal("AwaitingDocuments", Next("InProgress", "RequestDocuments", specialist));
        Assert.Null(Next("AwaitingDocuments", "Submit", specialist));
        Assert.Equal("InProgress", Next("AwaitingDocuments", "Resume", specialist));
        Assert.Equal("Submitted", Next("InProgress", "Submit", specialist));
        Assert.Null(Next("Submitted", "Approve", specialist));
        Assert.Equal("CorrectionRequested", Next("Submitted", "Correct", other));
        Assert.Null(Next("CorrectionRequested", "Submit", other));
        Assert.Equal("Submitted", Next("CorrectionRequested", "Submit", specialist));
        Assert.Equal("Approved", Next("Submitted", "Approve", other));
        Assert.Null(Next("Approved", "Offer", other));
        Assert.Equal("Offered", Next("Approved", "Reassess", other));
    }

    [Fact]
    public void VehicleDamageUsesOnlyDistinctEvidenceInThisReport()
    {
        Guid id = Guid.NewGuid();
        var item = new VehicleDamageItem(1, "Synthetic", [id]);
        var draft = new ReportDraftRequest(null, null, [id], [item]);
        Assert.Empty(AssessmentEndpoints.ValidateDraft(draft));
        foreach (var invalid in new[] { item with { VehiclePosition = 3 }, item with { Description = " " },
            item with { AttachmentIds = [id, id] }, item with { AttachmentIds = [Guid.NewGuid()] } })
            Assert.Contains("damageItems", AssessmentEndpoints.ValidateDraft(draft with { DamageItems = [invalid] }).Keys);
    }

    [Fact]
    public void AnEmptyDraft_AndAFullOne_AreAccepted()
    {
        Assert.Empty(AssessmentEndpoints.ValidateDraft(new ReportDraftRequest(null, null, null)));
        Assert.Empty(AssessmentEndpoints.ValidateDraft(
            new ReportDraftRequest(0, "Synthetic\r\nnote", [Guid.NewGuid()])));
    }

    [Theory]
    [InlineData(-1L, null, 0, "estimatedFinancialAmountRials")]
    [InlineData(1_000_000_000_000_001L, null, 0, "estimatedFinancialAmountRials")]
    [InlineData(null, " ", 0, "notes")]
    [InlineData(null, "a\tb", 0, "notes")]
    [InlineData(null, null, 21, "attachmentIds")]
    public void WhatIsOutsideTheLimits_NamesTheField(long? amount, string? notes, int files, string field)
    {
        Guid[] attachments = [.. Enumerable.Range(0, files).Select(_ => Guid.NewGuid())];

        Assert.Equal(
            [field],
            AssessmentEndpoints.ValidateDraft(new ReportDraftRequest(amount, notes, attachments)).Keys);
    }

    [Fact]
    public void TheAcceptanceWindow_Is24Hours() =>
        Assert.Equal(TimeSpan.FromHours(24), AssessmentEndpoints.AcceptanceWindow);
}
