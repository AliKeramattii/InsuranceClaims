using System.Text.Json;
using InsuranceClaims.Modules.Case.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class CaseAddressLookupTests
{
    [Fact]
    public async Task MissingHostConfigurationLeavesBothProviderOperationsUnavailable()
    {
        const string Offline = "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True";
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline));
        var configuration = host.Services.GetRequiredService<IConfiguration>();
        configuration["Neshan:SearchApiKey"] = string.Empty;
        configuration["Neshan:ReverseApiKey"] = string.Empty;
        var lookup = host.Services.GetRequiredService<ICaseAddressLookup>();
        CancellationToken token = TestContext.Current.CancellationToken;

        Assert.Equal(AddressLookupOutcome.NotConfigured, (await lookup.SearchAsync("Synthetic lookup", new(0, 0), token)).Outcome);
        Assert.Equal(AddressLookupOutcome.NotConfigured, (await lookup.ReverseAsync(new(0, 0), token)).Outcome);
    }

    [Fact]
    public void PointRequiresBothCoordinatesAndRejectsOutOfRangeValues()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CaseMapPoint>("""{"latitude":0}""", options));
        Assert.False(new CaseMapPoint(90.1m, 0).IsValid());
        Assert.False(new CaseMapPoint(0, -180.1m).IsValid());
        Assert.True(new CaseMapPoint(-90, 180).IsValid());
    }
}
