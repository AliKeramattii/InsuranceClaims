using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlTenantDomainTests(SqlSchemaFixture fixture)
{
    private const string Domains = "/api/organization/domains";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AdminsCanRegisterAndReadOnlyTheirOwnDomainsAndOwnershipIsRequiredToActivate()
    {
        string connection = fixture.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        foreach (Broker broker in new[] { data.A.Broker, data.B.Broker })
        {
            await data.GrantRoleAsync(broker, RoleTypes.BrokerageAdmin, TenantOperations.ReadDomains, TenantOperations.ManageDomains);
        }

        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            Configuration =
            {
                ["TenantRouting:SharedHosts"] = "127.0.0.1;shared.example.test",
                ["TenantRouting:ProxyHost"] = "ingress.internal.test",
                ["TenantRouting:TrustedProxies:0"] = "192.0.2.1",
            },
        });
        using HttpClient a = await host.SignedInAsync(data.A.Broker.AccountId, data.A.Broker.MembershipId, data.A.Broker.OrganizationId);
        using HttpClient b = await host.SignedInAsync(data.B.Broker.AccountId, data.B.Broker.MembershipId, data.B.Broker.OrganizationId);
        using HttpClient passwordOnly = await host.SignedInAsync(data.A.Broker.AccountId, data.A.Broker.MembershipId,
            data.A.Broker.OrganizationId, AuthLevels.Password);
        using HttpResponseMessage weakerSession = await passwordOnly.GetAsync(Domains, Cancel);
        await AssertProblemAsync(weakerSession, HttpStatusCode.Forbidden, "mfa_required");
        foreach (string reserved in new[] { "SHARED.example.test.", "ingress.internal.test" })
        {
            using HttpResponseMessage refused = await a.PostAsJsonAsync(Domains, new { hostname = reserved }, Cancel);
            await AssertProblemAsync(refused, HttpStatusCode.Conflict, "domain_unavailable");
        }

        string suffix = Guid.NewGuid().ToString("N");
        string canonical = $"xn--bcher-kva.{suffix}.example.test";
        a.DefaultRequestHeaders.Add("X-Tenant-Id", data.B.Broker.TenantId.ToString());
        using HttpResponseMessage registered = await a.PostAsJsonAsync(Domains,
            new { hostname = $"BÜCHER.{suffix}.example.test.", tenantId = data.B.Broker.TenantId, isActive = true }, Cancel);
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        Assert.True(registered.Headers.CacheControl?.NoStore);
        JsonElement row = await ReadBodyAsync(registered);
        Guid domainId = row.GetProperty("domainId").GetGuid();
        string path = $"{Domains}/{domainId:D}";
        string tag = registered.Headers.ETag!.ToString();
        Assert.Equal(canonical, row.GetProperty("hostname").GetString());
        Assert.False(row.GetProperty("isActive").GetBoolean());
        Assert.Equal(path, registered.Headers.Location!.OriginalString);

        using HttpResponseMessage detail = await a.GetAsync(path, Cancel);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.Equal(tag, detail.Headers.ETag!.ToString());
        using HttpResponseMessage foreign = await b.GetAsync(path, Cancel);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage foreignChange = await PostWithTagAsync(b, path + "/deactivate", tag);
        await AssertProblemAsync(foreignChange, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage missingTag = await a.PostAsync(path + "/activate", null, Cancel);
        Assert.Equal((HttpStatusCode)428, missingTag.StatusCode);
        using HttpResponseMessage activate = await PostWithTagAsync(a, path + "/activate", tag);
        await AssertProblemAsync(activate, HttpStatusCode.Conflict, "domain_ownership_verification_unavailable");

        using HttpResponseMessage taken = await b.PostAsJsonAsync(Domains, new { hostname = canonical }, Cancel);
        await AssertProblemAsync(taken, HttpStatusCode.Conflict, "domain_unavailable");
        using HttpResponseMessage list = await b.GetAsync(Domains, Cancel);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(0, (await ReadBodyAsync(list)).GetProperty("items").GetArrayLength());

        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        Assert.Null(await scope.ServiceProvider.GetRequiredService<ITenantDomainDirectory>().ResolveAsync(canonical, Cancel));
        var effect = Assert.Single(await data.AuditAsync(data.A), x => x.ActionCode == "TenantDomain.Register" && x.EvidenceClass == "A");
        Assert.Equal(domainId, effect.ResourceId);
        Assert.Equal(data.A.Broker.TenantId, effect.OwnerTenantId);
    }

    [Fact]
    public async Task ConcurrentRegistrationAllowsOnlyOneBrokerageToReserveTheCanonicalName()
    {
        string connection = fixture.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        foreach (Broker broker in new[] { data.A.Broker, data.B.Broker })
        {
            await data.GrantRoleAsync(broker, RoleTypes.BrokerageAdmin, TenantOperations.ManageDomains);
        }
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        using HttpClient a = await host.SignedInAsync(data.A.Broker.AccountId, data.A.Broker.MembershipId, data.A.Broker.OrganizationId);
        using HttpClient b = await host.SignedInAsync(data.B.Broker.AccountId, data.B.Broker.MembershipId, data.B.Broker.OrganizationId);
        string hostname = $"race-{Guid.NewGuid():N}.example.test";

        var results = await Task.WhenAll(a.PostAsJsonAsync(Domains, new { hostname }, Cancel),
            b.PostAsJsonAsync(Domains, new { hostname = hostname.ToUpperInvariant() + "." }, Cancel));
        using HttpResponseMessage first = results[0];
        using HttpResponseMessage second = results[1];
        Assert.Single(results, x => x.StatusCode == HttpStatusCode.Created);
        await AssertProblemAsync(Assert.Single(results, x => x.StatusCode == HttpStatusCode.Conflict),
            HttpStatusCode.Conflict, "domain_unavailable");
        await using OrgDbContext org = OrgDbContext.Create(connection);
        TenantDomain domain = await org.TenantDomains.SingleAsync(x => x.Hostname == hostname, Cancel);
        Assert.Equal(first.StatusCode == HttpStatusCode.Created ? data.A.Broker.TenantId : data.B.Broker.TenantId, domain.TenantId);
        Assert.False(domain.IsActive);
    }

    private static async Task<HttpResponseMessage> PostWithTagAsync(HttpClient client, string path, string tag)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.TryAddWithoutValidation("If-Match", tag);
        return await client.SendAsync(request, Cancel);
    }

    [Fact]
    public async Task CanonicalDomainIsUniqueAndOnlyActiveMappingsResolve()
    {
        string connectionString = fixture.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        string domainA = $"a-{Guid.NewGuid():N}.claims.example.test";
        string domainB = $"b-{Guid.NewGuid():N}.example.test";
        string disabled = $"disabled-{Guid.NewGuid():N}.example.test";

        await using (OrgDbContext org = OrgDbContext.Create(connectionString))
        {
            org.AddRange(new TenantDomain(domainA, data.A.Broker.TenantId, true),
                new TenantDomain(domainB, data.B.Broker.TenantId, true),
                new TenantDomain(disabled, data.B.Broker.TenantId, false));
            await org.SaveChangesAsync(Cancel);
        }

        await using (OrgDbContext org = OrgDbContext.Create(connectionString))
        {
            org.Add(new TenantDomain(domainA.ToUpperInvariant() + ".", data.B.Broker.TenantId, true));
            DbUpdateException duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => org.SaveChangesAsync(Cancel));
            Assert.Equal(2627, Assert.IsType<SqlException>(duplicate.InnerException).Number);
        }

        await using ApiTestHost host = await ApiTestHost.StartAsync(connectionString);
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        ITenantDomainDirectory domains = scope.ServiceProvider.GetRequiredService<ITenantDomainDirectory>();
        TenantDomainDestination? a = await domains.ResolveAsync(domainA.ToUpperInvariant() + ".", Cancel);
        TenantDomainDestination? b = await domains.ResolveAsync(domainB, Cancel);
        Assert.Equal(data.A.Broker.TenantId, a?.TenantId);
        Assert.Equal(data.A.Broker.OrganizationId, a?.OrganizationId);
        Assert.Equal(data.B.Broker.TenantId, b?.TenantId);
        Assert.Equal(data.B.Broker.OrganizationId, b?.OrganizationId);
        Assert.Null(await domains.ResolveAsync(disabled, Cancel));
        Assert.Null(await domains.ResolveAsync($"unknown-{Guid.NewGuid():N}.example.test", Cancel));

        await using (OrgDbContext org = OrgDbContext.Create(connectionString))
        {
            Organization organization = await org.Organizations.SingleAsync(
                item => item.OrganizationId == data.B.Broker.OrganizationId, Cancel);
            organization.AccessState = "Inactive";
            await org.SaveChangesAsync(Cancel);
        }

        Assert.Null(await domains.ResolveAsync(domainB, Cancel));
    }
}
