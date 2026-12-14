using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlTenantDomainTests(SqlSchemaFixture fixture)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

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
