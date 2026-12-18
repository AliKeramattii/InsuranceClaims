using System.Net;
using System.Text.Json;
using InsuranceClaims.Host.Locations;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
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
        configuration["Neshan:Enabled"] = "true";
        configuration["Neshan:SearchApiKey"] = string.Empty;
        configuration["Neshan:ReverseApiKey"] = string.Empty;
        var lookup = host.Services.GetRequiredService<ICaseAddressLookup>();
        CancellationToken token = TestContext.Current.CancellationToken;

        Assert.Equal(AddressLookupOutcome.NotConfigured, (await lookup.SearchAsync("Synthetic lookup", new(0, 0), token)).Outcome);
        Assert.Equal(AddressLookupOutcome.NotConfigured, (await lookup.ReverseAsync(new(0, 0), token)).Outcome);
    }

    [Theory]
    [InlineData(false, 10, "synthetic-key", 403, AddressLookupOutcome.NotConfigured, 0)]
    [InlineData(true, 0, "synthetic-key", 403, AddressLookupOutcome.NotConfigured, 0)]
    [InlineData(true, 10, "invalid key", 403, AddressLookupOutcome.NotConfigured, 0)]
    [InlineData(true, 10, "synthetic-key", 403, AddressLookupOutcome.Unavailable, 1)]
    [InlineData(true, 10, "synthetic-key", 429, AddressLookupOutcome.RateLimited, 1)]
    public async Task ProviderFailuresAndInvalidConfigurationDoNotRetryOrReturnAnAddress(
        bool enabled, int dailyLimit, string key, int status, AddressLookupOutcome outcome, int requestCount)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Neshan:Enabled"] = enabled.ToString(),
            ["Neshan:RequestsPerDay"] = dailyLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Neshan:ReverseApiKey"] = key,
        }).Build();
        using var budget = new NeshanRequestBudget(configuration);
        using var handler = new FailingNeshanHandler((HttpStatusCode)status);
        using HttpClient client = new(handler) { BaseAddress = new Uri("https://api.neshan.org") };
        var lookup = new NeshanAddressLookup(client, configuration, budget, new Feature(true), new Tenant());

        var result = await lookup.ReverseAsync(new(35, 51), TestContext.Current.CancellationToken);

        Assert.Equal(outcome, result.Outcome);
        Assert.Equal(requestCount, handler.RequestCount);
    }

    [Fact]
    public async Task DisabledFeatureDoesNotReachTheConfiguredNeshanProvider()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Neshan:Enabled"] = "true",
            ["Neshan:RequestsPerDay"] = "10",
            ["Neshan:ReverseApiKey"] = "synthetic-key",
        }).Build();
        using var budget = new NeshanRequestBudget(configuration);
        using var handler = new FailingNeshanHandler(HttpStatusCode.Forbidden);
        using HttpClient client = new(handler) { BaseAddress = new Uri("https://api.neshan.org") };
        var lookup = new NeshanAddressLookup(client, configuration, budget, new Feature(false), new Tenant());

        Assert.Equal(AddressLookupOutcome.NotConfigured,
            (await lookup.ReverseAsync(new(35, 51), TestContext.Current.CancellationToken)).Outcome);
        Assert.Equal(0, handler.RequestCount);
    }

    private sealed class Feature(bool enabled) : IOptionalFeatures
    {
        public Task<bool> IsEnabledAsync(string feature, Guid organizationId, CancellationToken token) => Task.FromResult(enabled);
    }

    private sealed class Tenant : ICurrentTenant
    {
        public TenantContext Context { get; } = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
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

    private sealed class FailingNeshanHandler(HttpStatusCode status) : HttpMessageHandler
    {
        internal int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }
}
