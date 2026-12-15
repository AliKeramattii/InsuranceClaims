using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Isolation between two synthetic tenants over HTTP and on the contexts, on the real database
/// (AC-T032-03). The endpoints have no tenant condition of their own, so the cross-tenant tests
/// fail if the filter is removed.
/// </summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlTenantIsolationTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Read_OwnCase_Succeeds_ForEachTenant()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);

        foreach (SeededTenant tenant in new[] { scenario.Data.A, scenario.Data.B })
        {
            using HttpClient client = await scenario.SignedInAsync(tenant);

            JsonElement body = await client.GetFromJsonAsync<JsonElement>($"/api/cases/{tenant.CaseId}", Cancel);

            Assert.Equal(tenant.CaseId, body.GetProperty("caseId").GetGuid());
            Assert.Equal(tenant.Address, body.GetProperty("manualAddress").GetString());
        }
    }

    [Fact]
    public async Task Summary_CountsOnlyTheCallersOwnCases_ByState()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        using HttpClient client = await scenario.SignedInAsync(scenario.Data.A);

        JsonElement body = await client.GetFromJsonAsync<JsonElement>("/api/cases/summary", Cancel);

        Assert.Equal(1, body.GetProperty("total").GetInt32());
        Assert.Equal(6, body.GetProperty("byState").GetArrayLength());
        Assert.Equal(
            1,
            body.GetProperty("byState").EnumerateArray()
                .Single(x => x.GetProperty("state").GetString() == "Draft").GetProperty("count").GetInt32());
        Assert.All(
            body.GetProperty("byState").EnumerateArray().Where(x => x.GetProperty("state").GetString() != "Draft"),
            x => Assert.Equal(0, x.GetProperty("count").GetInt32()));
    }

    [Fact]
    public async Task OperationalCaseReportFiltersDatesAndCountsOnlyTheCallersClosedCases()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        foreach (var tenant in new[] { scenario.Data.A, scenario.Data.B })
        {
            await scenario.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET State = 'Closed' WHERE CaseId = @id;", tenant.CaseId);
        }
        using HttpClient caller = await scenario.SignedInAsync(scenario.Data.A);
        const string report = "/api/reports/cases?state=Closed&from=2026-01-01&before=2026-01-02";
        JsonElement result = await caller.GetFromJsonAsync<JsonElement>(report, Cancel);
        var count = Assert.Single(result.GetProperty("counts").EnumerateArray());
        Assert.Equal("Closed", count.GetProperty("state").GetString());
        Assert.Equal(1, count.GetProperty("count").GetInt64());
        var item = Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal(scenario.Data.A.CaseId, item.GetProperty("id").GetGuid());

        JsonElement secondPage = await caller.GetFromJsonAsync<JsonElement>(report + "&offset=1", Cancel);
        Assert.Empty(secondPage.GetProperty("items").EnumerateArray());
        Assert.Single(secondPage.GetProperty("counts").EnumerateArray());
        using HttpResponseMessage otherTenantFilter = await caller.GetAsync(
            report + "&brokerageOrganizationId=" + scenario.Data.B.Broker.OrganizationId, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, otherTenantFilter.StatusCode);
    }

    [Fact]
    public async Task Read_AnotherTenantsCase_Is404_ExactlyLikeAMissingCase()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        using HttpClient client = await scenario.SignedInAsync(scenario.Data.A);

        using HttpResponseMessage foreign = await client.GetAsync($"/api/cases/{scenario.Data.B.CaseId}", Cancel);
        using HttpResponseMessage missing = await client.GetAsync($"/api/cases/{Guid.NewGuid()}", Cancel);

        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "resource_unavailable");
        Assert.Equal(await WithoutTraceIdAsync(missing), await WithoutTraceIdAsync(foreign));
    }

    [Fact]
    public async Task List_ContainsOnlyTheCasesOfTheSessionsTenant()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        using HttpClient asA = await scenario.SignedInAsync(scenario.Data.A);
        using HttpClient asB = await scenario.SignedInAsync(scenario.Data.B);

        Assert.Equal([scenario.Data.A.CaseId], await ListedAsync(asA, "/api/cases"));
        Assert.Equal([scenario.Data.B.CaseId], await ListedAsync(asB, "/api/cases"));
    }

    [Fact]
    public async Task Update_OwnCase_Succeeds()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        using HttpClient client = await scenario.SignedInAsync(scenario.Data.A);

        using HttpResponseMessage response = await client.PutIfMatchAsync(
            Facts(scenario.Data.A),
            new { lossKind = "Financial", manualAddress = "Synthetic new address" },
            await scenario.Data.ETagAsync(scenario.Data.A));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        CaseRecord stored = await scenario.Data.StoredCaseAsync(scenario.Data.A);
        Assert.Equal("Synthetic new address", stored.ManualAddress);
        Assert.Equal("Financial", stored.LossKind);
    }

    [Fact]
    public async Task Update_OfAnotherTenantsCase_Is404_AndChangesNothing()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        CaseRecord before = await scenario.Data.StoredCaseAsync(scenario.Data.B);
        using HttpClient client = await scenario.SignedInAsync(scenario.Data.A);

        // Even with the current version of the other tenant's case.
        using HttpResponseMessage response = await client.PutIfMatchAsync(
            Facts(scenario.Data.B), new { manualAddress = "Synthetic intrusion" },
            await scenario.Data.ETagAsync(scenario.Data.B));

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "resource_unavailable");
        CaseRecord after = await scenario.Data.StoredCaseAsync(scenario.Data.B);
        Assert.Equal(before.ManualAddress, after.ManualAddress);
        Assert.Equal(before.RowVersion, after.RowVersion);
    }

    [Fact]
    public async Task TenantNamedByTheClient_GrantsNothing()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        SeededTenant a = scenario.Data.A;
        SeededTenant b = scenario.Data.B;
        using HttpClient client = await scenario.SignedInAsync(a);
        client.DefaultRequestHeaders.Add("X-Tenant-Id", b.Broker.TenantId.ToString());
        client.DefaultRequestHeaders.Add("X-Organization-Id", b.Broker.OrganizationId.ToString());
        string claim = $"?tenantId={b.Broker.TenantId}&ownerTenantId={b.Broker.TenantId}";

        using HttpResponseMessage read = await client.GetAsync($"/api/cases/{b.CaseId}{claim}", Cancel);
        List<Guid> listed = await ListedAsync(client, "/api/cases" + claim);
        using HttpResponseMessage intrusion = await client.PutIfMatchAsync(
            Facts(b) + claim,
            new { ownerTenantId = b.Broker.TenantId, manualAddress = "Synthetic intrusion" },
            await scenario.Data.ETagAsync(b));
        using HttpResponseMessage move = await client.PutIfMatchAsync(
            Facts(a) + claim,
            new { ownerTenantId = b.Broker.TenantId, manualAddress = "Synthetic new address" },
            await scenario.Data.ETagAsync(a));

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal([a.CaseId], listed);
        Assert.Equal(HttpStatusCode.NotFound, intrusion.StatusCode);
        Assert.Equal(b.Address, (await scenario.Data.StoredCaseAsync(b)).ManualAddress);
        Assert.Equal(HttpStatusCode.OK, move.StatusCode);
        Assert.Equal(a.Broker.TenantId, (await scenario.Data.StoredCaseAsync(a)).OwnerTenantId);
    }

    [Fact]
    public async Task SessionNamingAnotherAccountsMembership_Is403()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        using HttpClient client = await scenario.SignedInAsync(scenario.Data.A);
        // Simulate a corrupt server-side reference; normal issuance now checks the membership, too.
        await using IamDbContext iam = IamDbContext.Create(schema.RequireConnectionString());
        await iam.ReferenceSessions.Where(x => x.AccountId == scenario.Data.A.Broker.AccountId)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.MembershipId, scenario.Data.B.Broker.MembershipId)
                .SetProperty(x => x.ActingOrganizationId, scenario.Data.B.Broker.OrganizationId), Cancel);

        using HttpResponseMessage response = await client.GetAsync("/api/cases", Cancel);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "tenant_context_unavailable");
    }

    [Theory]
    [InlineData("UPDATE dbo.Org_Membership SET MembershipState = 'Suspended' WHERE MembershipId = @id;", true)]
    [InlineData("UPDATE dbo.Org_Membership SET MembershipState = 'Inactive' WHERE MembershipId = @id;", true)]
    [InlineData("UPDATE dbo.Org_Membership SET EffectiveUntil = '2026-01-02T00:00:00+00:00' WHERE MembershipId = @id;", true)]
    [InlineData("UPDATE dbo.Org_Membership SET EffectiveFrom = '9999-01-01T00:00:00+00:00' WHERE MembershipId = @id;", true)]
    [InlineData("UPDATE dbo.Org_Membership SET EffectiveFrom = NULL WHERE MembershipId = @id;", true)]
    [InlineData("UPDATE dbo.Org_Organization SET AccessState = 'Inactive' WHERE OrganizationId = @id;", false)]
    [InlineData("UPDATE dbo.Org_Organization SET AccessState = 'Suspended', SuspensionKind = 'Security' WHERE OrganizationId = @id;", false)]
    [InlineData("UPDATE dbo.Org_Organization SET AccessState = 'Suspended', SuspensionKind = 'Commercial' WHERE OrganizationId = @id;", false)]
    public async Task LosingTheMembership_ClosesTheNextRequest(string change, bool onMembership)
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        Broker broker = scenario.Data.A.Broker;
        using HttpClient client = await scenario.SignedInAsync(scenario.Data.A);
        using HttpResponseMessage before = await client.GetAsync("/api/cases", Cancel);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        await scenario.Data.ExecuteAsync(change, onMembership ? broker.MembershipId : broker.OrganizationId);
        using HttpResponseMessage after = await client.GetAsync("/api/cases", Cancel);

        await AssertProblemAsync(after, HttpStatusCode.Forbidden, "tenant_context_unavailable");
    }

    /// <summary>
    /// The negative control: the other tenant's row is there and only the filter hides it. If the
    /// filter is removed, the first assertion fails.
    /// </summary>
    [Fact]
    public async Task OnlyTheTenantFilter_HidesTheOtherTenantsRows()
    {
        string connectionString = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        await using CaseDbContext cases = CaseDbContext.Create(
            connectionString, TestTenant.For(data.A.Broker.TenantId));
        Guid[] both = [data.A.CaseId, data.B.CaseId];

        List<Guid> filtered = await cases.CaseRecords
            .Where(x => both.Contains(x.CaseId)).Select(x => x.CaseId).ToListAsync(Cancel);
        List<Guid> unfiltered = await cases.CaseRecords.IgnoreQueryFilters()
            .Where(x => both.Contains(x.CaseId)).Select(x => x.CaseId).ToListAsync(Cancel);

        Assert.Equal([data.A.CaseId], filtered);
        Assert.Equal(both.Order(), unfiltered.Order());
    }

    [Fact]
    public async Task WithoutATenant_NothingIsVisible()
    {
        string connectionString = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        await using CaseDbContext cases = CaseDbContext.Create(connectionString);
        await using DocDbContext doc = DocDbContext.Create(connectionString);

        Assert.Empty(await cases.CaseRecords.ToListAsync(Cancel));
        Assert.Empty(await doc.Documents.ToListAsync(Cancel));
        Assert.Empty(await doc.DocumentVersions.ToListAsync(Cancel));
        Assert.Empty(await doc.FileObjects.ToListAsync(Cancel));
    }

    [Fact]
    public async Task Documents_OfAnotherTenant_AreNeitherListedNorFound()
    {
        string connectionString = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        await using DocDbContext doc = DocDbContext.Create(
            connectionString, TestTenant.For(data.A.Broker.TenantId));

        Assert.Equal([data.A.DocumentId], await doc.Documents.Select(x => x.DocumentId).ToListAsync(Cancel));
        Assert.Equal([data.A.DocumentId], await doc.DocumentVersions.Select(x => x.DocumentId).ToListAsync(Cancel));
        Assert.Equal([data.A.FileId], await doc.FileObjects.Select(x => x.FileId).ToListAsync(Cancel));
        Assert.False(await doc.FileObjects.AnyAsync(x => x.FileId == data.B.FileId, Cancel));
    }

    [Fact]
    public async Task BulkUpdateAndDelete_CannotReachAnotherTenant()
    {
        string connectionString = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        await using CaseDbContext cases = CaseDbContext.Create(
            connectionString, TestTenant.For(data.A.Broker.TenantId));
        IQueryable<CaseRecord> target = cases.CaseRecords.Where(x => x.CaseId == data.B.CaseId);

        int updated = await target.ExecuteUpdateAsync(
            set => set.SetProperty(x => x.ManualAddress, "Synthetic intrusion"), Cancel);
        int deleted = await target.ExecuteDeleteAsync(Cancel);

        Assert.Equal(0, updated);
        Assert.Equal(0, deleted);
        Assert.Equal(data.B.Address, (await data.StoredCaseAsync(data.B)).ManualAddress);
    }

    [Fact]
    public async Task SavingARowObtainedPastTheFilter_IsRefused()
    {
        string connectionString = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        await using CaseDbContext cases = CaseDbContext.Create(
            connectionString, TestTenant.For(data.A.Broker.TenantId));
        CaseRecord foreign = await cases.CaseRecords.IgnoreQueryFilters()
            .SingleAsync(x => x.CaseId == data.B.CaseId, Cancel);
        foreign.ManualAddress = "Synthetic intrusion";

        await Assert.ThrowsAsync<InvalidOperationException>(() => cases.SaveChangesAsync(Cancel));

        Assert.Equal(data.B.Address, (await data.StoredCaseAsync(data.B)).ManualAddress);
    }

    private static string Facts(SeededTenant tenant) => $"/api/cases/{tenant.CaseId}/accident-facts";

    private static async Task<List<Guid>> ListedAsync(HttpClient client, string path)
    {
        JsonElement body = await client.GetFromJsonAsync<JsonElement>(path, Cancel);
        return [.. body.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("caseId").GetGuid())];
    }

    private static async Task<string> WithoutTraceIdAsync(HttpResponseMessage response)
    {
        JsonElement body = await ReadBodyAsync(response);
        return string.Join(';', body.EnumerateObject()
            .Where(property => property.Name != "traceId")
            .Select(property => $"{property.Name}={property.Value}"));
    }

    /// <summary>Two committed tenants and a running API over the test database.</summary>
    private sealed class Scenario(TwoTenants data, ApiTestHost host) : IAsyncDisposable
    {
        internal TwoTenants Data => data;

        internal ApiTestHost Host => host;

        internal static async Task<Scenario> StartAsync(SqlSchemaFixture schema)
        {
            string connectionString = schema.RequireConnectionString();
            TwoTenants data = await TwoTenants.SeedAsync(connectionString);
            return new Scenario(data, await ApiTestHost.StartAsync(connectionString));
        }

        internal Task<HttpClient> SignedInAsync(SeededTenant tenant) => host.SignedInAsync(
            tenant.Broker.AccountId, tenant.Broker.MembershipId, tenant.Broker.OrganizationId);

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await data.DisposeAsync();
        }
    }
}
