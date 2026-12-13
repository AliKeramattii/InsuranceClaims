using InsuranceClaims.Modules.Clm.Api;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class ClaimResponseValidationTests
{
    [Theory]
    [InlineData("Accepted", null, true)]
    [InlineData("RequiresCorrection", "Synthetic reason", true)]
    [InlineData("AwaitingReassessment", "Synthetic reason", true)]
    [InlineData("CorrectableRejection", "Synthetic reason", true)]
    [InlineData("FinalRejection", "Synthetic reason", true)]
    [InlineData("RequiresCorrection", null, false)]
    [InlineData("AwaitingReassessment", "  ", false)]
    [InlineData("CorrectableRejection", null, false)]
    [InlineData("FinalRejection", "Synthetic\tinvalid", false)]
    [InlineData("UnderReview", null, false)]
    public void OnlyTheApprovedOutcomesAndReasonsAreAccepted(string outcome, string? reason, bool expected) =>
        Assert.Equal(expected, InsurerReferralEndpoints.IsResponse(outcome, reason));
}
