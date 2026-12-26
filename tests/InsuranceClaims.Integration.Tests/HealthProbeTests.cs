using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class HealthProbeTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ProbesHonorTheMountPointAndOnlyReadinessUsesTheSessionDatabase()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings("synthetic-invalid-connection")
        {
            Configuration = { ["TenantRouting:PathBase"] = "/insuranceclaims" },
        });
        using HttpClient client = host.Anonymous();
        using HttpResponseMessage outside = await client.GetAsync("/health/live", Cancel);
        using HttpResponseMessage live = await client.GetAsync("/insuranceclaims/health/live", Cancel);
        using HttpResponseMessage ready = await client.GetAsync("/insuranceclaims/health/ready", Cancel);

        Assert.Equal(HttpStatusCode.NotFound, outside.StatusCode);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal("Healthy", await live.Content.ReadAsStringAsync(Cancel));
        Assert.Equal("Unhealthy", await ready.Content.ReadAsStringAsync(Cancel));
        Assert.True(ready.Headers.CacheControl?.NoStore);
        Assert.DoesNotContain("synthetic-invalid-connection", host.Logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProviderConfigurationProbeReportsUnavailableDependenciesWithoutCallingThem()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(null)
        {
            Configuration = { ["Neshan:Enabled"] = "true", ["Outbox:DispatchEnabled"] = "true" },
        });
        var service = host.Services.GetRequiredService<HealthCheckService>();

        HealthReport report = await service.CheckHealthAsync(check => check.Name == "provider-configuration", Cancel);

        Assert.Equal(HealthStatus.Degraded, report.Status);
        string? missing = report.Entries["provider-configuration"].Description;
        foreach (string name in new[] { "otp-delivery", "private-storage", "file-scanner", "notification-sms", "neshan", "outbox-delivery" })
        {
            Assert.Contains(name, missing, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("captcha", missing, StringComparison.Ordinal); // Built in.
    }
}

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlHealthProbeTests(SqlSchemaFixture schema)
{
    [Fact]
    public async Task RealReferenceSessionDatabaseIsReadyWithUnconfiguredOptionalProviders()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(schema.RequireConnectionString()));
        using HttpClient client = host.Anonymous();
        using HttpResponseMessage response = await client.GetAsync("/health/ready", token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Degraded", await response.Content.ReadAsStringAsync(token));
    }
}
