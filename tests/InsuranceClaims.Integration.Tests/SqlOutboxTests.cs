using System.Collections.Concurrent;
using InsuranceClaims.Modules.Ntf.Contracts;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Net;
using InsuranceClaims.Host.Messaging;
using InsuranceClaims.Host.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The outbox dispatcher on the real database. The publisher is the only stand-in.</summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlOutboxTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithoutAPublisher_TheEventStaysPending()
    {
        await using TwoTenants data = await TwoTenants.SeedAsync(schema.RequireConnectionString());
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(schema.RequireConnectionString())
        {
            ConfigureServices = services => services.RemoveAll<IInAppNotificationPolicy>(),
        });
        await CreateEventAsync(host, data);

        DispatchResult result = await DispatchAsync(host);

        Assert.False(result.Available);
        Assert.Equal("Pending", Assert.Single(await data.OutboxAsync(data.A)).DispatchState);
    }

    [Fact]
    public async Task WithAPublisher_EachEventIsSentOnce()
    {
        await using TwoTenants data = await TwoTenants.SeedAsync(schema.RequireConnectionString());
        RecordingPublisher publisher = new(fails: false);
        await using ApiTestHost host = await HostAsync(publisher);
        await CreateEventAsync(host, data);
        Guid eventId = Assert.Single(await data.OutboxAsync(data.A)).EventId;

        DispatchResult first = await DispatchAsync(host);
        DispatchResult second = await DispatchAsync(host);

        Assert.True(first.Available);
        Assert.Single(publisher.Sent, eventId);
        Assert.Equal(0, second.Dispatched);
        Assert.Equal("Dispatched", Assert.Single(await data.OutboxAsync(data.A)).DispatchState);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFailedPublication_IsLeftUnknown_AndNotSentAgain(bool providerTimedOut)
    {
        await using TwoTenants data = await TwoTenants.SeedAsync(schema.RequireConnectionString());
        RecordingPublisher publisher = new(fails: true, providerTimedOut);
        await using ApiTestHost host = await HostAsync(publisher);
        await CreateEventAsync(host, data);
        Guid eventId = Assert.Single(await data.OutboxAsync(data.A)).EventId;

        DispatchResult first = await DispatchAsync(host);
        await DispatchAsync(host);

        Assert.Equal(1, first.Unknown);
        Assert.Single(publisher.Sent, eventId);
        Assert.Equal("Unknown", Assert.Single(await data.OutboxAsync(data.A)).DispatchState);
    }

    private Task<ApiTestHost> HostAsync(IOutboxPublisher publisher) =>
        ApiTestHost.StartAsync(new ApiTestHost.Settings(schema.RequireConnectionString())
        {
            WithProviders = true,
            ConfigureServices = services => services.AddSingleton(publisher),
        });

    private static async Task CreateEventAsync(ApiTestHost host, TwoTenants data)
    {
        using HttpClient client = await host.SignedInAsync(
            data.A.Broker.AccountId, data.A.Broker.MembershipId, data.A.Broker.OrganizationId);
        using HttpResponseMessage created = await client.PostWithKeyAsync(
            "/api/cases", new { manualAddress = "Synthetic address" }, Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }

    private static async Task<DispatchResult> DispatchAsync(ApiTestHost host)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>()
            .DispatchPendingAsync(1000, Cancel);
    }

    private sealed class RecordingPublisher(bool fails, bool providerTimedOut = false) : IOutboxPublisher
    {
        public ConcurrentBag<Guid> Sent { get; } = [];

        public bool IsConfigured => true;

        public Task PublishAsync(OutboxEvent message, CancellationToken cancellationToken)
        {
            Sent.Add(message.EventId);
            if (providerTimedOut)
            {
                throw new OperationCanceledException("Synthetic provider deadline.", cancellationToken);
            }
            return fails
                ? throw new InvalidOperationException("Synthetic publisher failure.")
                : Task.CompletedTask;
        }
    }
}
