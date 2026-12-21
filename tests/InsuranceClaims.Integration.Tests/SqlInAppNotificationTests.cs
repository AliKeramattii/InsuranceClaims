using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Host.Messaging;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Ntf.Notifications;
using InsuranceClaims.Modules.Ntf.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlInAppNotificationTests(SqlSchemaFixture schema)
{
    private const string Inbox = "/api/notifications";
    private const string PersonalInbox = "/api/personal/notifications";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, true, false, "Accepted", 1)]
    [InlineData(true, true, true, "Unknown", 1)]
    [InlineData(true, false, false, "Suppressed", 0)]
    [InlineData(false, true, false, "Suppressed", 0)]
    public async Task BusinessSmsRechecksRecipientAndClaimsOnce(bool enabled, bool entitled, bool timeout,
        string expected, int calls)
    {
        string connection = schema.RequireConnectionString();
        await using var data = await TwoTenants.SeedAsync(connection);
        var broker = data.A.Broker;
        var receiver = new InAppNotificationRecipient(broker.TenantId, broker.AccountId, null);
        var policy = new TestPolicy(receiver, "Case.Closed");
        var wire = new SyntheticSms(enabled, timeout);
        var id = Guid.NewGuid();
        await using var database = NtfDbContext.Create(connection);
        await using var tenant = NtfDbContext.ForDelivery(database.Database.GetDbConnection(), broker.TenantId);
        tenant.Notifications.Add(new InAppNotification
        {
            NotificationId = id, OwnerTenantId = broker.TenantId, EventId = Guid.NewGuid(),
            EventType = policy.EventType, AccountId = broker.AccountId, CreatedAt = DateTimeOffset.UtcNow,
            SourceId = data.A.CaseId, SmsState = "Pending",
        });
        await tenant.SaveChangesAsync(Cancel);
        if (entitled) policy.Sources.Add(data.A.CaseId);
        async Task Dispatch(Guid owner)
        {
            await using var db = NtfDbContext.Create(connection);
            await using var org = OrgDbContext.Create(connection);
            var sender = new SmsDispatch(db, [policy], new InsuranceClaims.Modules.Org.Tenancy.BrokerageActivity(org),
                wire, wire, wire, TimeProvider.System, NullLogger<SmsDispatch>.Instance);
            await sender.DispatchAsync(owner, id, Cancel);
        }
        await Dispatch(data.B.Broker.TenantId);
        Assert.Equal(0, wire.Calls);
        await Task.WhenAll(Dispatch(broker.TenantId), Dispatch(broker.TenantId));
        await Dispatch(broker.TenantId);
        Assert.Equal(calls, wire.Calls);
        var receipt = await tenant.Notifications.AsNoTracking().SingleAsync(x => x.NotificationId == id, Cancel);
        Assert.Equal(expected, receipt.SmsState);
        Assert.NotNull(receipt.SmsUpdatedAt);
    }

    private sealed class SyntheticSms(bool enabled, bool timeout) : ISmsGateway, IVerifiedNotificationPhone, IOptionalNotificationPolicy
    {
        public int Calls;
        public bool IsConfigured => true;
        public Task<bool> IsSmsEnabledAsync(Guid organizationId, CancellationToken token) => Task.FromResult(enabled);
        public Task<bool> AllowEventAsync(Guid organizationId, DateTimeOffset createdAt, CancellationToken token) => Task.FromResult(enabled);
        public Task<string?> CurrentAsync(Guid accountId, CancellationToken token) => Task.FromResult<string?>("09000000000");
        public Task SendAsync(SmsMessage message, CancellationToken token)
        {
            Interlocked.Increment(ref Calls);
            Assert.Equal(SmsMessage.GenericNotice, message.Text);
            if (timeout) throw new TimeoutException();
            message.Receipt = "Accepted";
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task DurableInboxDeduplicatesDeliveryAndRechecksRecipientAndSourceRights()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        Broker owner = data.A.Broker;
        Broker other = data.B.Broker;
        var recipient = new InAppNotificationRecipient(owner.TenantId, owner.AccountId, owner.MembershipId);
        TestPolicy policy = new(recipient);
        await using ApiTestHost host = await HostAsync(connection, data, policy);
        using HttpClient client = await StaffAsync(host, owner);
        using HttpClient crossTenant = await StaffAsync(host, other);

        await using OrgDbContext org = OrgDbContext.Create(connection);
        Guid neighborMembership = Guid.NewGuid();
        org.Memberships.Add(new Membership
        {
            MembershipId = neighborMembership, AccountId = other.AccountId, OrganizationId = owner.OrganizationId,
            MembershipState = "Active", EffectiveFrom = host.Clock.GetUtcNow(),
        });
        await org.SaveChangesAsync(Cancel);
        using HttpClient neighbor = await host.SignedInAsync(other.AccountId, neighborMembership, owner.OrganizationId);

        await CreateDraftAsync(client);
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        await CreateDraftAsync(client);
        var events = await data.OutboxAsync(data.A);
        Assert.Equal(2, events.Count);
        policy.Sources.UnionWith(events.Select(x => x.SourceId));

        await Task.WhenAll(DispatchAsync(host), DispatchAsync(host));
        Assert.All(await data.OutboxAsync(data.A), x => Assert.Equal("Dispatched", x.DispatchState));
        var page = await ListAsync(client, Inbox + "?limit=1");
        var latest = Assert.Single(page.Items);
        Assert.Equal(events.Max(x => x.CreatedAt), latest.CreatedAt);
        Assert.Equal(2, page.Total);
        Assert.Equal(2, await UnreadAsync(client, Inbox));
        Assert.Null(latest.ReadAt);
        Assert.Single((await ListAsync(client, Inbox + "?offset=1&limit=1")).Items);
        Assert.Equal(0, await UnreadAsync(neighbor, Inbox));
        Assert.Equal(0, await UnreadAsync(crossTenant, Inbox));
        string readPath = $"{Inbox}/{latest.NotificationId}/read";
        using HttpResponseMessage wrongRecipient = await neighbor.PostAsync(readPath, null, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, wrongRecipient.StatusCode);
        using HttpResponseMessage wrongTenant = await crossTenant.PostAsync(readPath, null, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, wrongTenant.StatusCode);

        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using HttpResponseMessage withoutCsrf = await client.PostAsync(readPath, null, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, withoutCsrf.StatusCode);
        await ApiTestHost.AddCsrfTokenAsync(client);
        using HttpResponseMessage read = await client.PostAsync(readPath, null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);
        DateTimeOffset firstRead = Assert.IsType<DateTimeOffset>(
            Assert.Single((await ListAsync(client, Inbox + "?limit=1")).Items).ReadAt);
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        using HttpResponseMessage repeat = await client.PostAsync(readPath, null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, repeat.StatusCode);

        await using OperationsDbContext operations = OperationsDbContext.Create(connection);
        Guid replay = events.MaxBy(x => x.CreatedAt)!.EventId;
        await operations.OutboxEvents.Where(x => x.EventId == replay)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.DispatchState, "Pending"), Cancel);
        await DispatchAsync(host);
        var replayed = await ListAsync(client, Inbox);
        Assert.Equal(2, replayed.Total);
        Assert.Equal(firstRead, replayed.Items[0].ReadAt);
        Assert.Equal(latest.NotificationId, replayed.Items[0].NotificationId);
        Assert.Equal(1, await UnreadAsync(client, Inbox));
        Assert.Single((await ListAsync(client, Inbox + "?unreadOnly=true")).Items);

        JsonElement body = await client.GetFromJsonAsync<JsonElement>(Inbox, Cancel);
        Assert.Equal(new[] { "createdAt", "notificationId", "preview", "readAt" },
            body.GetProperty("items")[0].EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        policy.Visible = false;
        Assert.Equal(0, await UnreadAsync(client, Inbox));
        Assert.Empty((await ListAsync(client, Inbox)).Items);
        using HttpResponseMessage revokedSource = await client.PostAsync(readPath, null, Cancel);
        Assert.Equal(HttpStatusCode.NotFound, revokedSource.StatusCode);

        policy.Visible = true;
        await org.Memberships.Where(x => x.MembershipId == owner.MembershipId)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.EffectiveUntil, host.Clock.GetUtcNow()), Cancel);
        using HttpResponseMessage revokedMembership = await client.GetAsync(Inbox, Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, revokedMembership.StatusCode);
    }

    [Fact]
    public async Task FailedProjectionRemainsPendingAndPersonalInboxUsesTheVerifiedDestination()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        Broker owner = data.A.Broker;
        var recipient = new InAppNotificationRecipient(owner.TenantId, owner.AccountId, MembershipId: null);
        TestPolicy policy = new(recipient) { FailDelivery = true };
        await using ApiTestHost host = await HostAsync(connection, data, policy);
        using HttpClient staff = await StaffAsync(host, owner);
        await CreateDraftAsync(staff);
        OutboxEvent message = Assert.Single(await data.OutboxAsync(data.A));
        policy.Sources.Add(message.SourceId);

        string pathA = "/b/test-a" + PersonalInbox;
        string pathB = "/b/test-b" + PersonalInbox;
        using HttpClient personal = await PersonalAsync(host, owner.AccountId, data.A, "/b/test-a");
        using HttpClient otherTenant = await PersonalAsync(host, owner.AccountId, data.B, "/b/test-b");
        await DispatchAsync(host);
        Assert.Equal("Pending", Assert.Single(await data.OutboxAsync(data.A)).DispatchState);
        Assert.Empty((await ListAsync(personal, pathA)).Items);

        policy.FailDelivery = false;
        host.Clock.Advance(TimeSpan.FromSeconds(31));
        await DispatchAsync(host);
        InAppNotificationItem item = Assert.Single((await ListAsync(personal, pathA)).Items);
        Assert.Equal(message.CreatedAt, item.CreatedAt);
        Assert.Equal(0, await UnreadAsync(staff, Inbox));
        Assert.Empty((await ListAsync(otherTenant, pathB)).Items);
        using HttpResponseMessage wrongDestination = await personal.GetAsync(pathB, Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongDestination.StatusCode);
        using HttpResponseMessage read = await personal.PostAsync($"{pathA}/{item.NotificationId}/read", null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);
        Assert.Equal(0, await UnreadAsync(personal, pathA));
    }

    private static Task<ApiTestHost> HostAsync(string connection, TwoTenants data, TestPolicy policy) =>
        ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            WithProviders = true,
            ConfigureServices = services => services.AddSingleton<IInAppNotificationPolicy>(policy),
            Configuration = new Dictionary<string, string>
            {
                ["Branding:Brokerages:test-a:OrganizationId"] = data.A.Broker.OrganizationId.ToString(),
                ["Branding:Brokerages:test-b:OrganizationId"] = data.B.Broker.OrganizationId.ToString(),
            },
        });

    private static Task<HttpClient> StaffAsync(ApiTestHost host, Broker broker) =>
        host.SignedInAsync(broker.AccountId, broker.MembershipId, broker.OrganizationId);

    private static async Task<HttpClient> PersonalAsync(ApiTestHost host, Guid accountId, SeededTenant tenant, string path)
    {
        string reference;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<IamDbContext>();
            await using var transaction = await database.Database.BeginTransactionAsync(Cancel);
            reference = await scope.ServiceProvider.GetRequiredService<SessionService>()
                .IssueInTransactionAsync(transaction.GetDbTransaction(), accountId, null, null, AuthLevels.Otp,
                    Cancel, personalTenantId: tenant.Broker.TenantId);
            await transaction.CommitAsync(Cancel);
        }

        var options = host.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(SessionCookie.PersonalScheme);
        string ticket = options.TicketDataFormat.Protect(
            new AuthenticationTicket(SessionCookie.TicketFor(reference), SessionCookie.PersonalScheme));
        var destination = new TenantRequestContext(tenant.Broker.TenantId, tenant.Broker.OrganizationId, "Synthetic tenant");
        CookieContainer cookies = new();
        cookies.Add(host.Address, new Cookie(SessionCookie.PersonalCookieName(destination), ticket, "/") { Secure = true });
        var client = host.Anonymous(cookies);
        await ApiTestHost.AddCsrfTokenAsync(client, path + "/api/auth/antiforgery");
        return client;
    }

    private static async Task CreateDraftAsync(HttpClient client)
    {
        using var response = await client.PostWithKeyAsync(
            "/api/cases", new { manualAddress = "Synthetic address" }, Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task DispatchAsync(ApiTestHost host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>().DispatchPendingAsync(1000, Cancel);
    }

    private static async Task<InAppNotificationPage> ListAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Cancel);
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync(Cancel)}");
        return (await response.Content.ReadFromJsonAsync<InAppNotificationPage>(Cancel))!;
    }

    private static async Task<int> UnreadAsync(HttpClient client, string path) =>
        (await client.GetFromJsonAsync<InAppUnreadCount>(path + "/unread-count", Cancel))!.UnreadCount;

    // Exercises the dispatch boundary for an existing event using synthetic authorization.
    private sealed class TestPolicy(InAppNotificationRecipient recipient, string type = "Case.DraftCreated") : IInAppNotificationPolicy
    {
        public string EventType => type;
        internal HashSet<Guid> Sources { get; } = [];
        internal bool Visible { get; set; } = true;
        internal bool FailDelivery { get; set; }

        public Task<IReadOnlyCollection<InAppNotificationRecipient>> ResolveRecipientsAsync(
            InAppNotificationEvent message, DbTransaction transaction, CancellationToken cancellationToken) =>
            message.TenantId != recipient.TenantId || !Sources.Contains(message.SourceId)
                ? Task.FromResult<IReadOnlyCollection<InAppNotificationRecipient>>([])
                : FailDelivery
                    ? Task.FromException<IReadOnlyCollection<InAppNotificationRecipient>>(new InvalidOperationException())
                    : Task.FromResult<IReadOnlyCollection<InAppNotificationRecipient>>(
                        [recipient, recipient, recipient with { TenantId = Guid.NewGuid() }]);

        // Return valid source IDs even for the wrong recipient to exercise the inbox's own scope.
        public Task<Guid[]> VisibleSourceIdsAsync(
            InAppNotificationRecipient requested, CancellationToken cancellationToken) =>
            Task.FromResult(Visible ? Sources.ToArray() : []);
    }
}
