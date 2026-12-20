using InsuranceClaims.Modules.Asm.Api;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Checks on the report draft that need no database server.</summary>
public sealed class AssessmentValidationTests
{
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
