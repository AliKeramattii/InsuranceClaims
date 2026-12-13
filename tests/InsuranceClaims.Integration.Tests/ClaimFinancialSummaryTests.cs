using InsuranceClaims.Modules.Clm.Api;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class ClaimFinancialSummaryTests
{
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
}
