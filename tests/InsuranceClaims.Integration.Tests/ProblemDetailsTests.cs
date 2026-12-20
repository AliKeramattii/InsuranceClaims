using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using InsuranceClaims.Host.Messaging;
using InsuranceClaims.Modules.Ntf.Contracts;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Every error has one shape and says nothing about the inside of the application (AC-T032-07), and
/// the dispatcher does nothing without either delivery route. No database server is needed.
/// </summary>
public sealed class ProblemDetailsTests
{
    private const string Secret = "synthetic-internal-detail-8c1f";
    private const string Failing = "/api/synthetic/failing";
    private const string Reading = "/api/synthetic/reading";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task AnUnhandledFailure_Is500_WithoutAnyDetailOfIt(string environment)
    {
        await using ApiTestHost host = await HostAsync(environment);
        using HttpClient client = host.Anonymous();

        using HttpResponseMessage response = await client.GetAsync(Failing, Cancel);

        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "unexpected_failure");
        string body = await response.Content.ReadAsStringAsync(Cancel);
        Assert.DoesNotContain(Secret, body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperation", body, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, host.Logs.All, StringComparison.Ordinal);
        Assert.Contains("Request failed with 500 (InvalidOperationException)", host.Logs.All, StringComparison.Ordinal);
    }

    /// <summary>In Development the framework throws on a bad body; it must still be a plain 400.</summary>
    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task ABodyThatIsNotJson_Is400_WithoutTheParserMessage(string environment)
    {
        await using ApiTestHost host = await HostAsync(environment);
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);
        using StringContent broken = new($"{{ \"value\": {Secret}", Encoding.UTF8, "application/json");
        using StringContent plain = new(Secret, Encoding.UTF8, "text/plain");
        using ByteArrayContent untyped = new(Encoding.UTF8.GetBytes(Secret));

        using HttpResponseMessage malformed = await client.PostAsync(Reading, broken, Cancel);
        using HttpResponseMessage unstated = await client.PostAsync(Reading, untyped, Cancel);
        using HttpResponseMessage otherType = await client.PostAsync(Reading, plain, Cancel);

        await AssertProblemAsync(malformed, HttpStatusCode.BadRequest, "invalid_request");
        await AssertProblemAsync(unstated, HttpStatusCode.UnsupportedMediaType, "unsupported_media");
        // Routing matches another content type to no endpoint, and that is refused by default.
        await AssertProblemAsync(otherType, HttpStatusCode.Unauthorized, "authentication_required");
        Assert.DoesNotContain(Secret, await malformed.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
        Assert.DoesNotContain("Json", await malformed.Content.ReadAsStringAsync(Cancel), StringComparison.Ordinal);
    }

    /// <summary>The host has no database, so reaching for data fails inside the application.</summary>
    [Fact]
    public async Task AnUnavailableDatabase_IsNotDescribedToTheCaller()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient client = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());

        using HttpResponseMessage response = await client.GetAsync("/api/cases", Cancel);

        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "unexpected_failure");
    }

    [Fact]
    public async Task EveryRefusalOfTheFramework_HasTheSameShape()
    {
        await using ApiTestHost host = await HostAsync("Production");
        using HttpClient client = host.Anonymous();

        using HttpResponseMessage unknownPath = await client.GetAsync("/api/does-not-exist", Cancel);
        using HttpResponseMessage noToken = await client.PostAsJsonAsync(Reading, new { value = "x" }, Cancel);
        using HttpResponseMessage wrongMethod = await client.GetAsync(Reading, Cancel);

        await AssertProblemAsync(unknownPath, HttpStatusCode.Unauthorized, "authentication_required");
        await AssertProblemAsync(noToken, HttpStatusCode.BadRequest, "antiforgery_rejected");
        await AssertUniformAsync(wrongMethod);
    }

    [Fact]
    public async Task TheTraceId_IsTheOneTheCallerSent_SoThatLogsCanBeJoined()
    {
        await using ApiTestHost host = await HostAsync("Production");
        using HttpClient client = host.Anonymous();
        const string Trace = "4bf92f3577b34da6a3ce929d0e0e4736";
        client.DefaultRequestHeaders.Add("traceparent", $"00-{Trace}-00f067aa0ba902b7-01");

        using HttpResponseMessage response = await client.GetAsync(Failing, Cancel);

        JsonElement body = await ReadBodyAsync(response);
        Assert.Equal(Trace, body.GetProperty("traceId").GetString());
        Assert.Contains(Trace, host.Logs.All, StringComparison.Ordinal);
    }

    /// <summary>
    /// The host has no database: the dispatcher answers without touching it, so nothing is marked as
    /// sent while there is nowhere to send it.
    /// </summary>
    [Fact]
    public async Task WithoutAPublisherOrInternalPolicy_TheDispatcherDoesNothingAndSaysSo()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            ConfigureServices = services => services.RemoveAll<IInAppNotificationPolicy>(),
        });
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();

        Assert.False(scope.ServiceProvider.GetRequiredService<IOutboxPublisher>().IsConfigured);
        DispatchResult result = await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>()
            .DispatchPendingAsync(10, Cancel);

        Assert.Equal(new DispatchResult(Available: false, 0, 0), result);
        Assert.Contains("No outbox publisher is configured", host.Logs.All, StringComparison.Ordinal);
    }

    private static Task<ApiTestHost> HostAsync(string environment) =>
        ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            Environment = environment == "Development" ? Environments.Development : Environments.Production,
            ExtraEndpoints = app =>
            {
                app.MapGet(Failing, string () => throw new InvalidOperationException(Secret)).AllowAnonymous();
                app.MapPost(Reading, (Synthetic body) => body.Value).AllowAnonymous();
            },
        });

    private sealed record Synthetic(string Value);
}
