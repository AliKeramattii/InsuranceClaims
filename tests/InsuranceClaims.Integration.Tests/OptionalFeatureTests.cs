using System.Net;
using InsuranceClaims.Modules.Cfg.Features;
using InsuranceClaims.Modules.Iam.Contracts;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

public sealed class OptionalFeatureTests
{
    [Theory]
    [InlineData(true, null, null, false)]
    [InlineData(true, null, true, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, true, false)]
    public void EffectiveFeatureRequiresReadinessAndUsesTheCurrentBrokerageOverride(
        bool ready, bool? brokerage, bool? platform, bool expected) =>
        Assert.Equal(expected, FeatureState.Effective(ready, brokerage, platform));

    [Fact]
    public async Task FeatureSettingsRequirePlatformAuthenticationEvenBeforeDatabaseAccess()
    {
        var token = TestContext.Current.CancellationToken;
        await using var host = await ApiTestHost.StartAsync();
        using var browser = host.Anonymous();
        using var response = await browser.GetAsync($"/api/platform/feature-flags/{Guid.Empty}", token);
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "authentication_required");
        using var status = await browser.GetAsync("/api/platform/providers", token);
        await AssertProblemAsync(status, HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Theory]
    [InlineData("Authentication")]
    [InlineData("PersonalAccidentRegistration")]
    [InlineData("Audit")]
    [InlineData("DarkMode")]
    public void MandatoryAndUnapprovedFeaturesAreOutsideTheRegistry(string candidate)
    {
        Assert.False(PlatformFeatureActions.IsFeature(candidate));
        Assert.False(PlatformFeatureActions.IsAction(PlatformFeatureActions.Prefix + candidate));
    }
}
