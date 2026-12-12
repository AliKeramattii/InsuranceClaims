using InsuranceClaims.Modules.Case.Api;
using InsuranceClaims.Modules.Doc.Api;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The rules of the duplicate and document request bodies that need no stored data.</summary>
public sealed class ReviewCommandValidationTests
{
    [Fact]
    public void ADuplicateDecision_NeedsTheOriginalAndAReason()
    {
        Assert.Empty(CaseEndpoints.ValidateDuplicate(new DuplicateRequest(Guid.NewGuid(), "Synthetic reason")));
        Assert.Equal(
            ["originalCaseId", "reason"],
            CaseEndpoints.ValidateDuplicate(new DuplicateRequest(null, " ")).Keys.Order(StringComparer.Ordinal));
        Assert.Equal(
            "reason",
            Assert.Single(CaseEndpoints.ValidateDuplicate(
                new DuplicateRequest(Guid.NewGuid(), new string('x', 501))).Keys));
    }

    [Fact]
    public void TwentyItems_WithLineBreaks_AreAccepted()
    {
        DocumentRequestItemInput item = new("Synthetic first line\nsecond line", "VehiclePhoto", null);

        Assert.Empty(DocumentRequestEndpoints.Validate(
            new DocumentRequestCreate([.. Enumerable.Repeat(item, 20)])));
    }

    public static TheoryData<string> Broken =>
        ["missing", "none", "too-many", "null-item", "blank", "long", "control", "bad-category"];

    [Theory]
    [MemberData(nameof(Broken))]
    public void ABrokenRequest_IsRefused_WithoutRepeatingWhatWasSent(string broken)
    {
        DocumentRequestItemInput good = new("Synthetic", null, null);
        DocumentRequestItemInput?[]? items = broken switch
        {
            "missing" => null,
            "none" => [],
            "too-many" => [.. Enumerable.Repeat(good, 21)],
            "null-item" => [null],
            "blank" => [good with { Description = "  " }],
            "long" => [good with { Description = new string('x', 501) }],
            "control" => [good with { Description = "synthetic\0secret" }],
            _ => [good with { Category = "synthetic-secret" }],
        };

        Dictionary<string, string[]> errors = DocumentRequestEndpoints.Validate(new DocumentRequestCreate(items));

        Assert.Equal("items", Assert.Single(errors.Keys));
        Assert.DoesNotContain("secret", errors["items"][0], StringComparison.Ordinal);
    }
}
