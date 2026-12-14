using InsuranceClaims.Modules.Case.Api;
using InsuranceClaims.Modules.Case.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class PersonalCaseQueryTests
{
    [Fact]
    public void ListAndDetailQuery_UseOnlyCurrentGrantsInTheDestinationAndSelectLimitedData()
    {
        using CaseDbContext cases = CaseDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        Guid tenantId = Guid.NewGuid();
        Guid accountId = Guid.NewGuid();
        Guid caseId = Guid.NewGuid();
        var query = PersonalCaseEndpoints.VisibleCases(cases, tenantId, accountId, DateTimeOffset.UnixEpoch);

        string list = query.Skip(10).Take(51).ToQueryString();
        string detail = PersonalCaseEndpoints.VisibleCases(cases, tenantId, accountId, DateTimeOffset.UnixEpoch, caseId)
            .Take(2).ToQueryString();
        Assert.Contains(caseId.ToString(), detail, StringComparison.OrdinalIgnoreCase);
        Assert.All(new[] { list, detail }, sql =>
        {
            Assert.Contains(tenantId.ToString(), sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(accountId.ToString(), sql, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("[AccountId] = @", sql, StringComparison.Ordinal);
            Assert.Contains("[OwnerTenantId] = @", sql, StringComparison.Ordinal);
            Assert.Contains("[RevokedAt] IS NULL", sql, StringComparison.Ordinal);
            Assert.Contains("[EffectiveFrom] <= @", sql, StringComparison.Ordinal);
            Assert.Contains("[ExpiresAt] IS NULL", sql, StringComparison.Ordinal);
            Assert.Contains("[RegisteredAt] IS NOT NULL", sql, StringComparison.Ordinal);
            Assert.Contains("'Representative'", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("[FullName]", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("[Mobile]", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("[ManualAddress]", sql, StringComparison.Ordinal);
            Assert.DoesNotContain("[EvidenceId]", sql, StringComparison.Ordinal);
        });
    }
}
