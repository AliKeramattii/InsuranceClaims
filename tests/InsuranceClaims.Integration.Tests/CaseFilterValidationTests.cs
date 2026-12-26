using InsuranceClaims.Modules.Case.Api;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The filters of the case list, without stored data.</summary>
public sealed class CaseFilterValidationTests
{
    [Fact]
    public void SearchUsesExactReferenceAndIranCalendarBoundaries()
    {
        Guid caseId = Guid.NewGuid();
        Dictionary<string, string[]> errors = [];
        CaseSearchFilter filter = CaseEndpoints.ValidateSearch(caseId.ToString(), "2026-12-13", "2026-12-14", errors);
        Assert.Empty(errors);
        Assert.Equal(caseId, filter.CaseId);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 20, 30, 0, TimeSpan.Zero), filter.CreatedFrom);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 20, 30, 0, TimeSpan.Zero), filter.CreatedBefore);
        // The database accepts and compares UTC instants only.
        Assert.Equal(TimeSpan.Zero, filter.CreatedFrom!.Value.Offset);
    }

    [Theory]
    [InlineData("2026-12-13", "2026-12-13", "createdBefore")]
    [InlineData("2026-12-14", "2026-12-13", "createdBefore")]
    [InlineData("2026-12-13T23:59:59Z", null, "createdFrom")]
    [InlineData(null, "2026-02-30", "createdBefore")]
    public void SearchRejectsNonCalendarDatesAndEmptyRanges(string? from, string? before, string field)
    {
        Dictionary<string, string[]> errors = [];
        CaseEndpoints.ValidateSearch(null, from, before, errors);
        Assert.Equal(field, Assert.Single(errors.Keys));
    }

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
