using InsuranceClaims.Modules.Case.Api;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The filters of the case list, without stored data.</summary>
public sealed class CaseFilterValidationTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("Draft", "Ready")]
    [InlineData("Duplicate", "NotConfirmed")]
    public void KnownValues_AreAccepted(string? state, string? readiness) =>
        Assert.Empty(CaseEndpoints.ValidateFilters(state, readiness));

    [Theory]
    [InlineData("open", null, "state")]
    [InlineData("", null, "state")]
    [InlineData("synthetic-secret", null, "state")]
    [InlineData(null, "ready", "reviewReadiness")]
    [InlineData(null, "", "reviewReadiness")]
    public void OtherValues_AreRefused_WithoutRepeatingThem(string? state, string? readiness, string field)
    {
        Dictionary<string, string[]> errors = CaseEndpoints.ValidateFilters(state, readiness);

        Assert.Equal(field, Assert.Single(errors.Keys));
        Assert.DoesNotContain("synthetic-secret", errors[field][0], StringComparison.Ordinal);
    }
}
