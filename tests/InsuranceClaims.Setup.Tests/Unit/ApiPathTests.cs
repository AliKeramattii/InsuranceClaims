using InsuranceClaims.Host.Setup;
using Xunit;

namespace InsuranceClaims.Setup.Tests.Unit;

public sealed class ApiPathTests
{
    [Theory]
    [InlineData("/api", true)]
    [InlineData("/API/setup/status", true)]
    [InlineData("/apiary", false)]
    [InlineData("/setup/api", false)]
    public void IsApiPath_MatchesOnlyTheApiSegment(string path, bool expected)
    {
        Assert.Equal(expected, SetupEndpoints.IsApiPath(path));
    }
}
