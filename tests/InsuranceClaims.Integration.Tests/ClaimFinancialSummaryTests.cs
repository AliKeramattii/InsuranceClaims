using InsuranceClaims.Modules.Clm.Api;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class ClaimFinancialSummaryTests
{
    [Fact]
    public void SharesRequireDistinctRecipientsExactRialsAndIndependentEvidence()
    {
        VerifiedShare a = new(Guid.NewGuid(), 999999999999999999m, Guid.NewGuid(), Guid.NewGuid());
        VerifiedShare b = new(Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid());
        const decimal amount = 1000000000000000000m;
        Assert.True(InsurerReferralEndpoints.Balanced([a, b], amount));
        Assert.False(InsurerReferralEndpoints.Balanced([a, b], amount + 1));
        Assert.False(InsurerReferralEndpoints.Balanced([a, b], amount - 1));
        Assert.False(InsurerReferralEndpoints.Balanced([a, b with { PartyId = a.PartyId }], amount));
        Assert.False(InsurerReferralEndpoints.Balanced([a, b with { EvidenceVersionId = Guid.Empty }], amount));
        Assert.False(InsurerReferralEndpoints.Balanced([a, b with { AmountRials = 0 }], amount - 1));
        Assert.False(InsurerReferralEndpoints.Balanced([a, b with { AmountRials = 0.5m }], amount - 0.5m));
        Assert.False(InsurerReferralEndpoints.Balanced(null, amount));
    }

    [Fact]
    public void SettlementChecksEveryCurrentShareAgainstLatestValidPayments()
    {
        using var db = ClmDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True", TestTenant.For(Guid.NewGuid()));
        var sql = db.UnsettledShares(Guid.NewGuid()).ToQueryString();
        foreach (var column in new[] { "OwnerTenantId", "DecisionVersion", "RecipientPartyId", "PaymentId", "SUM", "Valid" })
            Assert.Contains(column, sql);
        Assert.Contains("RecipientAllocation", db.PaymentsNeedingBasisReview(Guid.NewGuid()).ToQueryString());
    }

    [Theory]
    [InlineData(99)]
    [InlineData(100)]
    [InlineData(101)]
    public void CompleteTotalsPreserveSeparateShortfallAndExcess(int count)
    {
        var rows = Enumerable.Repeat(((decimal?)100m, 100m), count - 2).Append((100m, 75m)).Append((100m, 125m));
        var total = ClaimFinancialSummary.Aggregate(rows);
        Assert.Equal((count * 100).ToString(), total.PaidAmountRials);
        Assert.Equal("0", total.BalanceRials);
        Assert.Equal("25", total.OutstandingRials);
        Assert.Equal("25", total.OverpaymentRials);
        var incomplete = ClaimFinancialSummary.Aggregate(rows.Append((null, 1m)));
        Assert.Null(incomplete.BalanceRials);
        Assert.Equal((count * 100 + 1).ToString(), incomplete.PaidAmountRials);
    }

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
    [InlineData("Accepted", 1, 100, 100, false, "Settled", null)]
    [InlineData("Accepted", 1, 0, 0, false, "ZeroApproved", null)]
    [InlineData("FinalRejection", null, null, 0, false, "FinalRejectionResolved", null)]
    [InlineData("Accepted", 1, 100, 100, true, null, "payment_basis_review_required")]
    [InlineData("Accepted", 2, 100, 100, false, null, "approved_payment_basis_required")]
    [InlineData("Accepted", 1, 100, 70, false, null, "payment_outstanding")]
    [InlineData("Accepted", 1, 100, 120, false, null, "payment_excess")]
    public void ReadinessRequiresCurrentApprovalAndUnambiguousBasisEvenWhenTotalsMatch(
        string state, int? decisionClaimVersion, int? approved, int paid, bool unresolvedBasis, string? outcome, string? blocker)
    {
        var decision = approved is { } amount
            ? new ClaimAmountDecision { VersionNumber = 3, ClaimVersionNumber = decisionClaimVersion!.Value, AmountRials = amount }
            : null;
        var result = ClaimSettlementReadiness.Evaluate(new(state, true, 1, decision, paid, false, false, false, unresolvedBasis));
        Assert.Equal(outcome, result.ProposedOutcome);
        Assert.Equal(decision?.VersionNumber, result.ApprovedAmountVersion);
        if (blocker is null)
        {
            Assert.Empty(result.Blockers);
        }
        else
        {
            Assert.Equal(blocker, Assert.Single(result.Blockers));
        }
    }

    [Fact]
    public void ReadinessPreservesIndependentObjectionDiscrepancyAndDispositionBlockers()
    {
        var result = ClaimSettlementReadiness.Evaluate(new("FinalRejection", false, 1, null, 0, true, true, true, false));
        Assert.Null(result.ProposedOutcome);
        Assert.Equal(["case_not_open", "claim_already_disposed", "claim_objection_pending", "financial_discrepancy_open"], result.Blockers);
    }

    [Fact]
    public void UnresolvedBasisUsesTenantScopedCurrentPaymentsAndExactApprovalAndRecipientInSql()
    {
        using var database = ClmDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True",
            TestTenant.For(Guid.NewGuid()));
        string sql = database.PaymentsNeedingBasisReview(Guid.NewGuid()).ToQueryString();
        Assert.Contains("[OwnerTenantId]", sql, StringComparison.Ordinal);
        Assert.Contains("NOT EXISTS", sql, StringComparison.Ordinal);
        Assert.Contains("[AmountDecisionVersionNumber]", sql, StringComparison.Ordinal);
        Assert.Contains("[ClaimVersionNumber]", sql, StringComparison.Ordinal);
        Assert.Contains("[RecipientPartyId]", sql, StringComparison.Ordinal);
        Assert.Contains("'Valid'", sql, StringComparison.Ordinal);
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
