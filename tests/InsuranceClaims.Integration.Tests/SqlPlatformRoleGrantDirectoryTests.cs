using System.Data.SqlTypes;
using System.Net;
using System.Text.Json;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Iam.Api;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.PlatformRoleGrantDirectoryTests;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlPlatformRoleGrantDirectoryTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DirectoryPagesStoredStatesAndAuditsReadsWithoutInferringHistory()
    {
        string connection = schema.RequireConnectionString();
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        (Guid actor, _, HttpClient browser) = await SqlPlatformOrganizationTests.PlatformSignInAsync(host, connection);
        using var platform = browser;
        await using IamDbContext iam = IamDbContext.Create(connection);
        DateTimeOffset now = host.Clock.GetUtcNow();
        PlatformRoleGrant[] added = [.. Enumerable.Range(0, 51).Select(index => new PlatformRoleGrant
        {
            PlatformGrantId = Guid.NewGuid(), AccountId = actor, AuthorityDecisionId = Guid.NewGuid(),
            OwnerApprovalEvidenceId = Guid.NewGuid(), IdentityEvidenceId = Guid.NewGuid(), RoleCode = "PlatformSuperAdmin",
            GrantState = index == 0 ? "Suspended" : "Revoked",
            EffectiveFrom = now.AddDays(-2),
            EffectiveUntil = index switch { 0 => now.AddDays(1), 1 => null, _ => now.AddDays(-1) },
        })];
        Guid[] addedIds = [.. added.Select(x => x.PlatformGrantId)];
        iam.AddRange(added);
        await iam.SaveChangesAsync(Cancel);

        try
        {
            PlatformRoleGrant[] stored = await iam.PlatformRoleGrants.AsNoTracking().ToArrayAsync(Cancel);
            PlatformRoleGrant[] expected = [.. stored.OrderByDescending(x => x.EffectiveFrom)
                .ThenByDescending(x => new SqlGuid(x.PlatformGrantId))];
            int pages = (expected.Length + 49) / 50;
            List<PlatformRoleGrantView> items = [];
            for (int page = 1; page <= pages + 1; page++)
            {
                string path = page == 1 ? GrantDirectoryPath : $"{GrantDirectoryPath}?page={page}";
                using HttpResponseMessage response = await platform.GetAsync(path, Cancel);
                JsonElement body = await SuccessBodyAsync(response);
                JsonElement[] pageItems = [.. body.GetProperty("items").EnumerateArray()];
                Assert.Equal(Math.Min(50, expected.Length - items.Count), pageItems.Length);
                foreach (JsonElement item in pageItems)
                {
                    items.Add(ReadGrant(item));
                }
                Assert.Equal(page < pages ? page + 1 : (int?)null, body.GetProperty("nextPage").Deserialize<int?>());
            }

            Assert.Equal(expected.Select(x => x.PlatformGrantId), items.Select(x => x.GrantId));
            foreach ((PlatformRoleGrant row, PlatformRoleGrantView item) in expected.Zip(items))
            {
                Assert.Equal(row.AccountId, item.AccountId);
                Assert.Equal(row.RoleCode, item.RoleCode);
                Assert.Equal(row.GrantState, item.GrantState);
                Assert.Equal(row.EffectiveFrom, item.EffectiveFrom);
                Assert.Equal(row.EffectiveUntil, item.EffectiveUntil);
            }

            foreach (PlatformRoleGrant row in added.Take(2))
            {
                using HttpResponseMessage response = await platform.GetAsync($"{GrantDirectoryPath}/{row.PlatformGrantId}", Cancel);
                Assert.Equal(Assert.Single(items, x => x.GrantId == row.PlatformGrantId),
                    ReadGrant(await SuccessBodyAsync(response)));
            }
            using HttpResponseMessage absent = await platform.GetAsync($"{GrantDirectoryPath}/{Guid.NewGuid()}", Cancel);
            await AssertProblemAsync(absent, HttpStatusCode.NotFound, "resource_unavailable");
            using HttpResponseMessage invalid = await platform.GetAsync($"{GrantDirectoryPath}?page=0", Cancel);
            await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "invalid_request");
            await AssertAuditedAsync(connection, actor, pages + 1, [added[0].PlatformGrantId, added[1].PlatformGrantId]);
        }
        finally
        {
            await iam.PlatformRoleGrants.Where(x => addedIds.Contains(x.PlatformGrantId)).ExecuteDeleteAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task DirectoryRejectsAnonymousOrganizationAndRevokedPlatformSessions()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        Broker broker = data.A.Broker;
        await data.GrantRoleAsync(broker, RoleTypes.BrokerageAdmin);
        using HttpClient member = await host.SignedInAsync(broker.AccountId, broker.MembershipId, broker.OrganizationId);
        using HttpClient anonymous = host.Anonymous();
        (Guid actor, Guid grant, HttpClient browser) = await SqlPlatformOrganizationTests.PlatformSignInAsync(host, connection);
        using var platform = browser;

        foreach (string path in new[] { GrantDirectoryPath, $"{GrantDirectoryPath}/{grant}" })
        {
            using HttpResponseMessage challenge = await anonymous.GetAsync(path, Cancel);
            await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
            using HttpResponseMessage denied = await member.GetAsync(path, Cancel);
            await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        }

        await using IamDbContext iam = IamDbContext.Create(connection);
        await iam.PlatformRoleGrants.Where(x => x.PlatformGrantId == grant)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.GrantState, "Revoked"), Cancel);
        foreach (string path in new[] { GrantDirectoryPath, $"{GrantDirectoryPath}/{grant}" })
        {
            using HttpResponseMessage staleSession = await platform.GetAsync(path, Cancel);
            await AssertProblemAsync(staleSession, HttpStatusCode.Unauthorized, "authentication_required");
        }
        await AssertAuditedAsync(connection, actor, 0, []);
        await AssertAuditedAsync(connection, broker.AccountId, 0, []);
    }

    [Fact]
    public async Task DirectoryDisclosesNeitherListNorDetailWhenAuditFails()
    {
        string connection = schema.RequireConnectionString();
        var audit = new UnavailableDisclosureAudit();
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            WithProviders = true,
            ConfigureServices = services => services.AddSingleton<IDisclosureAudit>(audit),
        });
        (Guid actor, Guid grant, HttpClient browser) = await SqlPlatformOrganizationTests.PlatformSignInAsync(host, connection);
        using var platform = browser;

        foreach (string path in new[] { GrantDirectoryPath, $"{GrantDirectoryPath}/{grant}" })
        {
            using HttpResponseMessage refused = await platform.GetAsync(path, Cancel);
            await AssertProblemAsync(refused, HttpStatusCode.InternalServerError, "unexpected_failure");
            string body = await refused.Content.ReadAsStringAsync(Cancel);
            Assert.DoesNotContain(grant.ToString(), body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(actor.ToString(), body, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(2, audit.Attempts);
        await AssertAuditedAsync(connection, actor, 0, []);
    }

    private static async Task<JsonElement> SuccessBodyAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await ReadBodyAsync(response);
    }

    private static PlatformRoleGrantView ReadGrant(JsonElement item)
    {
        Assert.Equal(10, item.EnumerateObject().Count());
        foreach (string property in new[] { "grantedByAccountId", "grantedAt", "revokedByAccountId", "revokedAt" })
        {
            Assert.Equal(JsonValueKind.Null, item.GetProperty(property).ValueKind);
        }
        return item.Deserialize<PlatformRoleGrantView>(JsonSerializerOptions.Web)!;
    }

    private static async Task AssertAuditedAsync(string connection, Guid actor, int lists, Guid[] reads)
    {
        await using AudDbContext audit = AudDbContext.Create(connection);
        AuditEnvelope[] events = await audit.AuditEnvelopes.IgnoreQueryFilters().Where(x => x.ActorAccountId == actor
            && (x.ActionCode == "PlatformRoleGrant.List" || x.ActionCode == "PlatformRoleGrant.Read")).ToArrayAsync(Cancel);

        Assert.Equal(lists + reads.Length, events.Length);
        Assert.Equal(events.Length, events.Select(x => x.CorrelationId).Distinct().Count());
        Assert.Equal(reads.Select(id => (Guid?)id).Order(),
            events.Where(x => x.ActionCode == "PlatformRoleGrant.Read").Select(x => x.ResourceId).Order());
        Assert.All(events, observation =>
        {
            bool list = observation.ActionCode == "PlatformRoleGrant.List";
            Assert.Equal("B", observation.EvidenceClass);
            Assert.Equal("SensitiveAccess", observation.AuditKind);
            Assert.Equal(list ? "PlatformRoleGrantDirectory" : "PlatformRoleGrant", observation.ResourceKind);
            if (list)
            {
                Assert.Equal(Guid.Empty, observation.ResourceId);
            }
            Assert.Null(observation.OwnerTenantId);
            Assert.Null(observation.ActingOrganizationId);
            Assert.False(string.IsNullOrWhiteSpace(observation.CorrelationId));
        });
    }

    private sealed class UnavailableDisclosureAudit : IDisclosureAudit
    {
        private int attempts;
        public int Attempts => Volatile.Read(ref attempts);

        public Task RecordDisclosureAsync(AuditEffect disclosure, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref attempts);
            throw new InvalidOperationException("Synthetic audit storage failure.");
        }
    }
}
