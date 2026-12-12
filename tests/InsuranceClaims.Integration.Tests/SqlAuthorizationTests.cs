using System.Net;
using System.Net.Http.Json;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Role and resource authorization over HTTP on the real database (AC-T032-06). Every refusal is
/// checked to have left the stored case as it was.
/// </summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlAuthorizationTests(SqlSchemaFixture schema)
{
    private static readonly TenantOperation[] CaseOperations =
        [
            TenantOperations.ReadCase, TenantOperations.CreateDraftCase, TenantOperations.UpdateDraftCase,
            TenantOperations.UpdateCaseDetails,
        ];

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithoutASession_EveryCaseEndpointIs401()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        using HttpClient client = scenario.Host.Anonymous();

        await AssertEverythingRefusedAsync(
            scenario, client, HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Theory]
    [InlineData(RoleTypes.Broker)]
    [InlineData(RoleTypes.Operator)]
    public async Task BrokerAndOperator_MayReadCreateAndUpdateTheirCases(string roleType)
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        await scenario.ReplaceRolesAsync(roleType, CaseOperations);
        using HttpClient client = await scenario.SignedInAsync(AuthLevels.Password);

        using HttpResponseMessage list = await client.GetAsync("/api/cases", Cancel);
        using HttpResponseMessage read = await client.GetAsync(Case(scenario.Data.A), Cancel);
        using HttpResponseMessage create = await CreateAsync(client);
        using HttpResponseMessage update = await UpdateAsync(scenario, client, scenario.Data.A);

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
    }

    /// <summary>The permission rows are there; the role type may not use them.</summary>
    [Theory]
    [InlineData(RoleTypes.Assessor)]
    [InlineData(RoleTypes.BrokerageAdmin)]
    [InlineData(RoleTypes.InsuranceCompanyAdmin)]
    [InlineData("SyntheticRole")]
    public async Task AWrongRole_Is403_EvenWithThePermissionLinked(string roleType)
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        await scenario.ReplaceRolesAsync(roleType, CaseOperations);
        using HttpClient client = await scenario.SignedInAsync();

        await AssertEverythingRefusedAsync(scenario, client, HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    public async Task AMemberWithoutARole_Is403()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        await scenario.Data.RevokeRolesAsync(scenario.Data.A.Broker);
        using HttpClient client = await scenario.SignedInAsync();

        await AssertEverythingRefusedAsync(scenario, client, HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    public async Task ARoleWithoutThePermission_Is403()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        await scenario.ReplaceRolesAsync(RoleTypes.Broker);
        using HttpClient client = await scenario.SignedInAsync();

        await AssertEverythingRefusedAsync(scenario, client, HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    public async Task TheRightToRead_DoesNotAllowCreatingOrUpdating()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        await scenario.ReplaceRolesAsync(RoleTypes.Broker, TenantOperations.ReadCase);
        using HttpClient client = await scenario.SignedInAsync();

        using HttpResponseMessage read = await client.GetAsync(Case(scenario.Data.A), Cancel);
        using HttpResponseMessage create = await CreateAsync(client);
        using HttpResponseMessage update = await UpdateAsync(scenario, client, scenario.Data.A);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        await AssertProblemAsync(create, HttpStatusCode.Forbidden, "permission_denied");
        await AssertProblemAsync(update, HttpStatusCode.Forbidden, "permission_denied");
        Assert.Equal(1, await scenario.Data.CaseCountAsync(scenario.Data.A));
        Assert.Equal(scenario.Data.A.Address, (await scenario.Data.StoredCaseAsync(scenario.Data.A)).ManualAddress);
    }

    [Fact]
    public async Task AnotherTenantsCase_Is404_ForAFullyPermittedMember()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        using HttpClient client = await scenario.SignedInAsync();

        using HttpResponseMessage read = await client.GetAsync(Case(scenario.Data.B), Cancel);
        using HttpResponseMessage update = await UpdateAsync(scenario, client, scenario.Data.B);

        await AssertProblemAsync(read, HttpStatusCode.NotFound, "resource_unavailable");
        await AssertProblemAsync(update, HttpStatusCode.NotFound, "resource_unavailable");
        Assert.Equal(scenario.Data.B.Address, (await scenario.Data.StoredCaseAsync(scenario.Data.B)).ManualAddress);
    }

    /// <summary>One account, a broker in its own brokerage and only an assessor in the other.</summary>
    [Fact]
    public async Task RolesOfOneMembership_DoNotCarryToAnother()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        Broker own = scenario.Data.A.Broker;
        Broker second = scenario.Data.B.Broker with { AccountId = own.AccountId, MembershipId = Guid.NewGuid() };
        await using (OrgDbContext org = OrgDbContext.Create(schema.RequireConnectionString()))
        {
            org.Add(new Membership
            {
                MembershipId = second.MembershipId,
                AccountId = second.AccountId,
                OrganizationId = second.OrganizationId,
                MembershipState = "Active",
                EffectiveFrom = Now,
            });
            await org.SaveChangesAsync(Cancel);
        }

        await scenario.Data.GrantRoleAsync(second, RoleTypes.Assessor, CaseOperations);
        using HttpClient asBroker = await scenario.SignedInAsync();
        using HttpClient asAssessor = await scenario.Host.SignedInAsync(
            second.AccountId, second.MembershipId, second.OrganizationId);

        using HttpResponseMessage allowed = await asBroker.GetAsync(Case(scenario.Data.A), Cancel);
        using HttpResponseMessage refused = await asAssessor.GetAsync(Case(scenario.Data.B), Cancel);

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await AssertProblemAsync(refused, HttpStatusCode.Forbidden, "permission_denied");
    }

    [Theory]
    [InlineData("UPDATE dbo.Org_MembershipRoleGrant SET GrantState = 'Revoked' WHERE OrganizationId = @id;", 1)]
    [InlineData("UPDATE dbo.Org_MembershipRoleGrant SET GrantState = 'Suspended' WHERE OrganizationId = @id;", 1)]
    [InlineData("UPDATE dbo.Org_MembershipRoleGrant SET EffectiveUntil = '2026-01-02T00:00:00+00:00' WHERE OrganizationId = @id;", 1)]
    [InlineData("UPDATE dbo.Org_MembershipRoleGrant SET EffectiveFrom = '9999-01-01T00:00:00+00:00' WHERE OrganizationId = @id;", 1)]
    [InlineData("UPDATE dbo.Org_MembershipRoleGrant SET EffectiveFrom = NULL WHERE OrganizationId = @id;", 1)]
    [InlineData("UPDATE dbo.Org_OrganizationRole SET RoleState = 'Retired' WHERE OrganizationId = @id;", 1)]
    [InlineData("UPDATE dbo.Org_OrganizationRole SET RolePolicyVersion = 2 WHERE OrganizationId = @id;", 1)]
    [InlineData("UPDATE dbo.Org_RolePermission SET EffectiveUntil = '2026-01-02T00:00:00+00:00' WHERE OrganizationId = @id;", 4)]
    public async Task LosingTheRight_ClosesTheNextRequest(string change, int rows)
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        using HttpClient client = await scenario.SignedInAsync();
        using HttpResponseMessage before = await client.GetAsync("/api/cases", Cancel);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        await scenario.Data.ExecuteAsync(change, scenario.Data.A.Broker.OrganizationId, rows);
        using HttpResponseMessage after = await client.GetAsync("/api/cases", Cancel);

        await AssertProblemAsync(after, HttpStatusCode.Forbidden, "permission_denied");
    }

    /// <summary>A session made without the code cannot use a membership that requires it (ADR-087).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APasswordSession_Is403_OnceTheMembershipRequiresMfa(bool becomesAdministrator)
    {
        await using Scenario scenario = await Scenario.StartAsync(schema);
        using HttpClient client = await scenario.SignedInAsync(AuthLevels.Password);
        using HttpResponseMessage before = await client.GetAsync("/api/cases", Cancel);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        if (becomesAdministrator)
        {
            await scenario.Data.GrantRoleAsync(scenario.Data.A.Broker, RoleTypes.BrokerageAdmin);
        }
        else
        {
            await scenario.Data.GrantRoleAsync(
                scenario.Data.A.Broker,
                RoleTypes.Broker,
                new TenantOperation("Synthetic.RecordPayment", "Case", RoleTypes.Broker));
        }

        await AssertEverythingRefusedAsync(scenario, client, HttpStatusCode.Forbidden, "mfa_required");

        using HttpClient strong = await scenario.SignedInAsync(AuthLevels.Mfa);
        using HttpResponseMessage after = await strong.GetAsync("/api/cases", Cancel);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    private static string Case(SeededTenant tenant) => $"/api/cases/{tenant.CaseId}";

    /// <summary>With the current version, so that only authorization can stop it.</summary>
    private static async Task<HttpResponseMessage> UpdateAsync(
        Scenario scenario, HttpClient client, SeededTenant tenant) =>
        await client.PutIfMatchAsync(
            $"{Case(tenant)}/accident-facts", new { manualAddress = "Synthetic new address" },
            await scenario.Data.ETagAsync(tenant));

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client) =>
        client.PostWithKeyAsync(
            "/api/cases", new { manualAddress = "Synthetic new case" }, Guid.NewGuid().ToString("N"));

    /// <summary>
    /// List, read, create and update are refused alike, and nothing changes. An anonymous client has no
    /// antiforgery token, and is answered 401 for the missing session, not 400 for the token.
    /// </summary>
    private static async Task AssertEverythingRefusedAsync(
        Scenario scenario, HttpClient client, HttpStatusCode status, string code)
    {
        CaseRecord before = await scenario.Data.StoredCaseAsync(scenario.Data.A);

        using HttpResponseMessage list = await client.GetAsync("/api/cases", Cancel);
        using HttpResponseMessage read = await client.GetAsync(Case(scenario.Data.A), Cancel);
        using HttpResponseMessage create = await CreateAsync(client);
        using HttpResponseMessage update = await UpdateAsync(scenario, client, scenario.Data.A);

        await AssertProblemAsync(list, status, code);
        await AssertProblemAsync(read, status, code);
        await AssertProblemAsync(create, status, code);
        await AssertProblemAsync(update, status, code);
        Assert.Equal(1, await scenario.Data.CaseCountAsync(scenario.Data.A));
        Assert.Equal(before.RowVersion, (await scenario.Data.StoredCaseAsync(scenario.Data.A)).RowVersion);
    }

    /// <summary>Two committed tenants, each member a broker with both case rights, and a running API.</summary>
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

        /// <summary>The member of tenant A.</summary>
        internal Task<HttpClient> SignedInAsync(string authLevel = AuthLevels.Mfa) => host.SignedInAsync(
            data.A.Broker.AccountId, data.A.Broker.MembershipId, data.A.Broker.OrganizationId, authLevel);

        internal async Task ReplaceRolesAsync(string roleType, params TenantOperation[] operations)
        {
            await data.RevokeRolesAsync(data.A.Broker);
            await data.GrantRoleAsync(data.A.Broker, roleType, operations);
        }

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await data.DisposeAsync();
        }
    }
}
