using InsuranceClaims.Modules.Clm.Api;
using InsuranceClaims.Modules.Clm.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class ClaimFinancialSummaryTests
{
    [Theory]
    [InlineData("1000000000000000000", true)]
    [InlineData("10000000000000000000", false)]
    [InlineData("1.0", false)]
    [InlineData("-1", false)]
    [InlineData("۱۲۳", false)]
    public void PaymentAmountParserAcceptsOnlyExactIntegerRials(string input, bool valid) =>
        Assert.Equal(valid, ClaimDraftEndpoints.TryParseRials(input, out _));

    [Theory]
    [InlineData(null, 0, null, null, null)]
    [InlineData(0, 0, "0", "0", "0")]
    [InlineData(100, 25, "75", "75", "0")]
    [InlineData(100, 110, "-10", "0", "10")]
    public void SeparatesUnknownBalanceFromZeroAndOverpayment(
        int? approved, int paid, string? balance, string? outstanding, string? excess)
    {
        ClaimFinancialSummary result = ClaimFinancialSummary.FromTotals(approved, paid);
        Assert.Equal(balance, result.BalanceRials);
        Assert.Equal(outstanding, result.OutstandingRials);
        Assert.Equal(excess, result.OverpaymentRials);
    }

    [Fact]
    public void PreservesRialsBeyondTheExactRangeOfJsonNumbers()
    {
        ClaimFinancialSummary result = ClaimFinancialSummary.FromTotals(9_007_199_254_740_993m, 1m);
        Assert.Equal("9007199254740993", result.ApprovedAmountRials);
        Assert.Equal("9007199254740992", result.BalanceRials);
    }

    [Theory]
    [InlineData(EntityState.Modified)]
    [InlineData(EntityState.Deleted)]
    public async Task ARecordedPaymentVersionCannotBeRewritten(EntityState change)
    {
        Guid tenantId = Guid.NewGuid();
        await using ClmDbContext database = ClmDbContext.Create(
            "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True", TestTenant.For(tenantId));
        ClaimPaymentVersion version = new()
        {
            OwnerTenantId = tenantId, CaseId = Guid.NewGuid(), RequestId = Guid.NewGuid(),
            PaymentId = Guid.NewGuid(), VersionNumber = 1, State = "Valid",
        };
        database.Attach(version);
        database.Entry(version).State = change;
        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => database.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Contains("append-only", refusal.Message);
    }
}
