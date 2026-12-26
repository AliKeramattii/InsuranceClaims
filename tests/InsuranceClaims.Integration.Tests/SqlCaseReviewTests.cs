using System.Net;
using System.Text.Json;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The case list filters, review readiness and duplicate hints on the real database.</summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlCaseReviewTests(SqlSchemaFixture schema)
{
    private const string Mobile = "09120000000";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheList_IsFilteredByStateAndReadiness_WithinTheTenant()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        Guid open = await s.AddCaseAsync(s.Data.A, x =>
        {
            x.State = "Open";
            x.CreatedAt = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero);
        });
        Guid ready = await s.AddCaseAsync(s.Data.A, x =>
        {
            x.State = "Open";
            x.CreatedAt = new DateTimeOffset(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
        });
        await s.ConfirmAsync(s.Data.A, ready);
        Guid foreign = await s.AddCaseAsync(s.Data.B, x => x.State = "Open");
        await s.ConfirmAsync(s.Data.B, foreign);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        Assert.Equal(new[] { open, ready }.Order(), (await IdsAsync(client, "?state=Open")).Order());
        Assert.Equal([s.Data.A.CaseId], await IdsAsync(client, "?state=Draft"));
        Assert.Equal([ready], await IdsAsync(client, "?reviewReadiness=Ready"));
        Assert.Equal([open], await IdsAsync(client, "?state=Open&reviewReadiness=NotConfirmed"));
        Assert.Equal(3, (await IdsAsync(client, string.Empty)).Length);
        Assert.Empty(await IdsAsync(client, "?state=Closed"));
        Assert.Equal([ready], await IdsAsync(client, $"?reference={ready}"));
        Assert.Empty(await IdsAsync(client, $"?reference={foreign}"));
        const string Window = "?state=Open&createdFrom=2026-12-12&createdBefore=2026-12-13";
        Assert.Equal([open], await IdsAsync(client, Window));
        using HttpResponseMessage summary = await client.GetAsync("/api/cases/summary" + Window, Cancel);
        Assert.Equal(1, (await ReadBodyAsync(summary)).GetProperty("total").GetInt32());

        using HttpResponseMessage first = await client.GetAsync("/api/cases?state=Open&limit=1", Cancel);
        JsonElement firstPage = await ReadBodyAsync(first);
        Guid firstId = Assert.Single(firstPage.GetProperty("items").EnumerateArray()).GetProperty("caseId").GetGuid();
        int nextOffset = firstPage.GetProperty("nextOffset").GetInt32();
        Assert.Equal(1, nextOffset);
        Assert.Equal(2, firstPage.GetProperty("total").GetInt32());
        using HttpResponseMessage second = await client.GetAsync($"/api/cases?state=Open&limit=1&offset={nextOffset}", Cancel);
        JsonElement secondPage = await ReadBodyAsync(second);
        Guid secondId = Assert.Single(secondPage.GetProperty("items").EnumerateArray()).GetProperty("caseId").GetGuid();
        Assert.Equal(new[] { open, ready }.Order(), new[] { firstId, secondId }.Order());
        Assert.False(secondPage.TryGetProperty("nextOffset", out _));

        // The number is of the whole filtered list, within the tenant, whatever page is asked for.
        Assert.Equal(2, await TotalAsync(client, "?state=Open&limit=1&offset=1"));
        Assert.Equal(2, await TotalAsync(client, "?state=Open&offset=50"));
        Assert.Equal(3, await TotalAsync(client, "?limit=1"));
        Assert.Equal(1, await TotalAsync(client, "?reviewReadiness=Ready"));
        Assert.Equal(1, await TotalAsync(client, Window + "&limit=1"));
        Assert.Equal(0, await TotalAsync(client, "?state=Closed"));
        Assert.Equal(0, await TotalAsync(client, $"?reference={foreign}"));

        static async Task<int> TotalAsync(HttpClient client, string query)
        {
            using HttpResponseMessage page = await client.GetAsync("/api/cases" + query, Cancel);
            return (await ReadBodyAsync(page)).GetProperty("total").GetInt32();
        }
    }

    [Fact]
    public async Task TheList_HoldsAtMost100_AndFiltersBeforeTheLimit()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        // The oldest case is the only open one; the limit must not hide it from its filter.
        Guid oldest = await s.AddCaseAsync(s.Data.A, x =>
        {
            x.State = "Open";
            x.CreatedAt = Now.AddDays(-1);
        });
        for (int index = 0; index < 100; index++)
        {
            await s.AddCaseAsync(s.Data.A, _ => { });
        }

        using HttpClient client = await s.SignedInAsync(s.Data.A);

        Guid[] all = await IdsAsync(client, string.Empty);
        Assert.Equal(100, all.Length);
        Assert.DoesNotContain(oldest, all);
        Assert.Equal([oldest], await IdsAsync(client, "?state=Open"));
        Assert.Contains(oldest, await IdsAsync(client, "?offset=100"));
    }

    [Theory]
    [InlineData("state=Unknown")]
    [InlineData("offset=-1")]
    [InlineData("limit=0")]
    [InlineData("limit=101")]
    public async Task AnInvalidFilterOrPage_Is400(string query)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response = await client.GetAsync($"/api/cases?{query}", Cancel);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_request");
    }

    [Fact]
    public async Task History_PaginatesNewestFirst_WithoutReadingAnotherCase()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        Guid caseId = await s.AddCaseAsync(s.Data.A, x => x.State = "Open");
        Guid older = await s.AddHistoryAsync(s.Data.A, caseId, Now.AddMinutes(-1));
        Guid newer = await s.AddHistoryAsync(s.Data.A, caseId, Now);
        await s.AddHistoryAsync(s.Data.A, s.Data.A.CaseId, Now.AddMinutes(1));
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpClient other = await s.SignedInAsync(s.Data.B);
        string path = $"/api/cases/{caseId}/history?limit=1";

        using HttpResponseMessage first = await client.GetAsync(path, Cancel);
        JsonElement firstPage = await ReadBodyAsync(first);
        Assert.Equal(newer, Assert.Single(firstPage.GetProperty("items").EnumerateArray()).GetProperty("changeId").GetGuid());
        int nextOffset = firstPage.GetProperty("nextOffset").GetInt32();
        using HttpResponseMessage second = await client.GetAsync($"{path}&offset={nextOffset}", Cancel);
        JsonElement secondPage = await ReadBodyAsync(second);
        Assert.Equal(older, Assert.Single(secondPage.GetProperty("items").EnumerateArray()).GetProperty("changeId").GetGuid());
        Assert.False(secondPage.TryGetProperty("nextOffset", out _));

        using HttpResponseMessage foreign = await other.GetAsync(path, Cancel);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");
    }

    [Fact]
    public async Task Review_IsNotConfirmedUntilARecordExists_AndCarriesTheCaseETag()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string path = $"/api/cases/{s.Data.A.CaseId}/review";

        using HttpResponseMessage before = await client.GetAsync(path, Cancel);
        await s.ConfirmAsync(s.Data.A, s.Data.A.CaseId);
        using HttpResponseMessage after = await client.GetAsync(path, Cancel);

        Assert.Equal(await s.Data.ETagAsync(s.Data.A), before.Headers.ETag!.Tag);
        Assert.Equal("NotConfirmed", (await ReadBodyAsync(before)).GetProperty("reviewReadiness").GetString());
        JsonElement review = await ReadBodyAsync(after);
        Assert.Equal("Ready", review.GetProperty("reviewReadiness").GetString());
        Assert.Equal(s.Data.A.Broker.AccountId, review.GetProperty("confirmedByAccountId").GetGuid());
    }

    [Fact]
    public async Task ReviewReportsCurrentPermissionsEvenAfterAChangeToTheSameSession()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Broker,
            TenantOperations.ResolveDuplicateCase, TenantOperations.ManageDocumentRequests);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string path = $"/api/cases/{s.Data.A.CaseId}/review";

        using HttpResponseMessage broker = await client.GetAsync(path, Cancel);
        Assert.True(broker.Headers.CacheControl?.NoStore == true);
        JsonElement permissions = (await ReadBodyAsync(broker)).GetProperty("permissions");
        Assert.True(permissions.GetProperty("updateDetails").GetBoolean());
        Assert.False(permissions.GetProperty("confirmReview").GetBoolean());
        Assert.True(permissions.GetProperty("resolveDuplicate").GetBoolean());
        Assert.True(permissions.GetProperty("manageDocumentRequests").GetBoolean());

        await s.Data.RevokeRolesAsync(s.Data.A.Broker);
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Operator,
            TenantOperations.ReadCase, TenantOperations.ConfirmCaseReview);

        using HttpResponseMessage operatorResponse = await client.GetAsync(path, Cancel);
        permissions = (await ReadBodyAsync(operatorResponse)).GetProperty("permissions");
        Assert.False(permissions.GetProperty("updateDetails").GetBoolean());
        Assert.True(permissions.GetProperty("confirmReview").GetBoolean());
        Assert.False(permissions.GetProperty("resolveDuplicate").GetBoolean());
        Assert.False(permissions.GetProperty("manageDocumentRequests").GetBoolean());
    }

    [Fact]
    public async Task Candidates_MatchOnMobile_OrOnTimeAndModelTogether()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        DateTimeOffset at = Now;
        Guid source = await s.AddCaseAsync(s.Data.A, x => Facts(x, Mobile, at), "Synthetic model");
        Guid byMobile = await s.AddCaseAsync(s.Data.A, x => Facts(x, Mobile, at.AddDays(-30)));
        Guid byTimeAndModel = await s.AddCaseAsync(
            s.Data.A, x => Facts(x, "09120000001", at.AddHours(24)), "Synthetic model");
        await s.AddCaseAsync(s.Data.A, x => Facts(x, null, at));
        await s.AddCaseAsync(s.Data.A, x => Facts(x, null, at.AddHours(25)), "Synthetic model");
        await s.AddCaseAsync(s.Data.A, x =>
        {
            Facts(x, Mobile, at);
            x.State = "Cancelled";
        });
        await s.AddCaseAsync(s.Data.B, x => Facts(x, Mobile, at), "Synthetic model");
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage response =
            await client.GetAsync($"/api/cases/{source}/duplicate-candidates", Cancel);

        Dictionary<Guid, string[]> found = (await ReadBodyAsync(response)).GetProperty("items").EnumerateArray()
            .ToDictionary(
                x => x.GetProperty("caseId").GetGuid(),
                x => x.GetProperty("matchedOn").EnumerateArray().Select(y => y.GetString()!).ToArray());
        Assert.Equal(new[] { byMobile, byTimeAndModel }.Order(), found.Keys.Order());
        Assert.Equal(["RegistrantMobile"], found[byMobile]);
        Assert.Equal(["AccidentTime", "VehicleModel"], found[byTimeAndModel]);
    }

    [Theory]
    [InlineData("review")]
    [InlineData("duplicate-candidates")]
    public async Task AnotherBrokerage_AndARoleWithoutTheRight_ReadNothing(string resource)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient own = await s.SignedInAsync(s.Data.A);
        using HttpClient other = await s.SignedInAsync(s.Data.B);
        string path = $"/api/cases/{s.Data.A.CaseId}/{resource}";

        using HttpResponseMessage foreign = await other.GetAsync(path, Cancel);
        await s.Data.RevokeRolesAsync(s.Data.A.Broker);
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Assessor);
        using HttpResponseMessage denied = await own.GetAsync(path, Cancel);

        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "permission_denied");
    }

    private static void Facts(CaseRecord record, string? mobile, DateTimeOffset at)
    {
        record.RegistrantMobile = mobile;
        record.AccidentOccurredAt = at;
    }

    private static async Task<Guid[]> IdsAsync(HttpClient client, string query)
    {
        using HttpResponseMessage response = await client.GetAsync("/api/cases" + query, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. (await ReadBodyAsync(response)).GetProperty("items").EnumerateArray()
            .Select(x => x.GetProperty("caseId").GetGuid())];
    }

    private sealed class Scenario(TwoTenants data, ApiTestHost host, string connectionString) : IAsyncDisposable
    {
        internal TwoTenants Data => data;

        internal static async Task<Scenario> StartAsync(SqlSchemaFixture schema)
        {
            string connectionString = schema.RequireConnectionString();
            TwoTenants data = await TwoTenants.SeedAsync(connectionString);
            ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString));
            return new Scenario(data, host, connectionString);
        }

        internal Task<HttpClient> SignedInAsync(SeededTenant tenant) => host.SignedInAsync(
            tenant.Broker.AccountId, tenant.Broker.MembershipId, tenant.Broker.OrganizationId);

        internal async Task<Guid> AddCaseAsync(SeededTenant tenant, Action<CaseRecord> change, string? model = null)
        {
            CaseRecord record = NewDraftCase(tenant.Broker);
            change(record);
            await using CaseDbContext cases =
                CaseDbContext.Create(connectionString, TestTenant.For(tenant.Broker.TenantId));
            cases.Add(record);
            if (model is not null)
            {
                cases.Add(new CaseVehicle
                {
                    OwnerTenantId = record.OwnerTenantId,
                    CaseId = record.CaseId,
                    VehicleId = Guid.NewGuid(),
                    Position = 1,
                    VehicleModel = model,
                });
            }

            await cases.SaveChangesAsync(Cancel);
            return record.CaseId;
        }

        internal async Task ConfirmAsync(SeededTenant tenant, Guid caseId)
        {
            await using CaseDbContext cases =
                CaseDbContext.Create(connectionString, TestTenant.For(tenant.Broker.TenantId));
            cases.Add(new CaseReview
            {
                OwnerTenantId = tenant.Broker.TenantId,
                CaseId = caseId,
                ConfirmedAt = Now,
                ConfirmedByAccountId = tenant.Broker.AccountId,
            });
            await cases.SaveChangesAsync(Cancel);
        }

        internal async Task<Guid> AddHistoryAsync(SeededTenant tenant, Guid caseId, DateTimeOffset occurredAt)
        {
            CaseHistory change = new()
            {
                OwnerTenantId = tenant.Broker.TenantId,
                CaseId = caseId,
                ChangeId = Guid.NewGuid(),
                ChangeKind = "ReviewConfirmed",
                BeforeState = "Open",
                AfterState = "Open",
                BeforeAfterFacts = "{}",
                ActorAccountId = tenant.Broker.AccountId,
                ActingOrganizationId = tenant.Broker.OrganizationId,
                OccurredAt = occurredAt,
            };
            await using CaseDbContext cases = CaseDbContext.Create(connectionString, TestTenant.For(tenant.Broker.TenantId));
            cases.Add(change);
            await cases.SaveChangesAsync(Cancel);
            return change.ChangeId;
        }

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await data.DisposeAsync();
        }
    }
}
