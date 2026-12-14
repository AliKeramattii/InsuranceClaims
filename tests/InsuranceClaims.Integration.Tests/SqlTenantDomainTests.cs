using System.Net;
using System.Net.Http.Json;
using InsuranceClaims.Host.Bootstrap;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlTenantDomainTests(SqlSchemaFixture fixture)
{
    private const string Domains = "/api/organization/domains";
    private const string DeploymentOperator = "S-1-5-21-1-2-3-1001";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DeploymentControlsActivationAndBrokerageAdminsCanReadOnlyTheirOwnDomains()
    {
        string connection = fixture.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        foreach (Broker broker in new[] { data.A.Broker, data.B.Broker })
        {
            await data.GrantRoleAsync(broker, RoleTypes.BrokerageAdmin, TenantOperations.ReadDomains, TenantOperations.ManageDomains);
        }

        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            ConfigureServices = services => services.AddTenantDomainDeployment(),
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
        string suffix = Guid.NewGuid().ToString("N");
        string canonical = $"xn--bcher-kva.{suffix}.example.test";
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        ITenantDomainDeployment deployment = scope.ServiceProvider.GetRequiredService<ITenantDomainDeployment>();
        Guid tenantA = data.A.Broker.TenantId;
        foreach (string reserved in new[] { "SHARED.example.test.", "ingress.internal.test" })
        {
            Assert.Null(await deployment.RegisterAsync(tenantA, reserved, DeploymentOperator, Cancel));
        }

        using HttpResponseMessage webRegistration = await a.PostAsJsonAsync(Domains, new { hostname = canonical }, Cancel);
        await AssertProblemAsync(webRegistration, HttpStatusCode.Forbidden, "access_denied");
        await using (OrgDbContext org = OrgDbContext.Create(connection))
        {
            Assert.False(await org.TenantDomains.AnyAsync(x => x.Hostname == canonical, Cancel));
        }

        var inactive = Assert.IsType<TenantDomainRegistration>(
            await deployment.RegisterAsync(tenantA, $"BÜCHER.{suffix}.example.test.", DeploymentOperator, Cancel));
        Assert.Equal(canonical, inactive.Hostname);
        Assert.False(inactive.IsActive);
        string path = $"{Domains}/{inactive.DomainId:D}";
        string tag = $"\"{inactive.Version}\"";

        using HttpResponseMessage detail = await a.GetAsync(path, Cancel);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.Equal(tag, detail.Headers.ETag!.ToString());
        using HttpResponseMessage foreign = await b.GetAsync(path, Cancel);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage foreignChange = await PostWithTagAsync(b, path + "/deactivate", tag);
        await AssertProblemAsync(foreignChange, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage webActivation = await PostWithTagAsync(a, path + "/activate", tag);
        await AssertProblemAsync(webActivation, HttpStatusCode.Forbidden, "access_denied");
        Assert.Equal(inactive, await deployment.InspectAsync(tenantA, canonical, Cancel));

        await using (AsyncServiceScope otherOperator = host.Services.CreateAsyncScope())
        {
            Assert.Null(await otherOperator.ServiceProvider.GetRequiredService<ITenantDomainDeployment>()
                .RegisterAsync(data.B.Broker.TenantId, canonical, DeploymentOperator, Cancel));
        }
        using HttpResponseMessage list = await b.GetAsync(Domains, Cancel);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(0, (await ReadBodyAsync(list)).GetProperty("items").GetArrayLength());

        ITenantDomainDirectory directory = scope.ServiceProvider.GetRequiredService<ITenantDomainDirectory>();
        Assert.Null(await directory.ResolveAsync(canonical, Cancel));
        Guid change = Guid.NewGuid();
        string approval = $"TenantDeployment:Approvals:{canonical}";
        IConfiguration approvalConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{approval}:TenantId"] = tenantA.ToString(),
            [$"{approval}:PathBase"] = "",
            [$"{approval}:Version"] = inactive.Version,
            [$"{approval}:Reference"] = change.ToString(),
            [$"{approval}:DomainChecked"] = "true",
            [$"{approval}:HttpsChecked"] = "true",
            [$"{approval}:RoutingChecked"] = "true",
        }).Build();
        Assert.Equal(2, await RunActivationAsync(tenantA, new ConfigurationBuilder().Build()));
        Assert.Equal(2, await RunActivationAsync(data.B.Broker.TenantId, approvalConfiguration));
        Assert.Null(await directory.ResolveAsync(canonical, Cancel));
        Assert.Equal(0, await RunActivationAsync(tenantA, approvalConfiguration));
        Assert.Equal(tenantA, (await directory.ResolveAsync(canonical, Cancel))?.TenantId);
        var active = Assert.IsType<TenantDomainRegistration>(await deployment.InspectAsync(tenantA, canonical, Cancel));
        using HttpResponseMessage deactivated = await PostWithTagAsync(a, path + "/deactivate", $"\"{active.Version}\"");
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.Equal(2, await RunActivationAsync(tenantA, approvalConfiguration));
        Assert.Null(await directory.ResolveAsync(canonical, Cancel));

        async Task<int> RunActivationAsync(Guid tenant, IConfiguration approvals)
        {
            await using AsyncServiceScope commandScope = host.Services.CreateAsyncScope();
            var command = ActivatorUtilities.CreateInstance<TenantDomainDeploymentCommand>(commandScope.ServiceProvider);
            return await command.RunAsync(new DeploymentOperatorConsole("InsuranceClaims_Test", "activate", canonical, tenant.ToString()),
                DeploymentOperator, approvals, Cancel);
        }
    }

    [Fact]
    public async Task ConcurrentRegistrationAllowsOnlyOneBrokerageToReserveTheCanonicalName()
    {
        string connection = fixture.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            ConfigureServices = services => services.AddTenantDomainDeployment(),
        });
        await using AsyncServiceScope a = host.Services.CreateAsyncScope();
        await using AsyncServiceScope b = host.Services.CreateAsyncScope();
        string hostname = $"race-{Guid.NewGuid():N}.example.test";

        var results = await Task.WhenAll(
            a.ServiceProvider.GetRequiredService<ITenantDomainDeployment>()
                .RegisterAsync(data.A.Broker.TenantId, hostname, DeploymentOperator, Cancel),
            b.ServiceProvider.GetRequiredService<ITenantDomainDeployment>()
                .RegisterAsync(data.B.Broker.TenantId, hostname.ToUpperInvariant() + ".", DeploymentOperator, Cancel));
        Assert.Single(results, x => x is not null);
        Assert.Single(results, x => x is null);
        await using OrgDbContext org = OrgDbContext.Create(connection);
        TenantDomain domain = await org.TenantDomains.SingleAsync(x => x.Hostname == hostname, Cancel);
        Assert.Equal(results[0] is not null ? data.A.Broker.TenantId : data.B.Broker.TenantId, domain.TenantId);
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
