using System.Net;
using System.Text.Json;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Parties and insurance policies of a case over HTTP on the real database.</summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlCasePartiesTests(SqlSchemaFixture schema)
{
    private const string Parties = "parties";
    private const string Policies = "insurance-policies";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Url(SeededTenant tenant, string resource) => $"/api/cases/{tenant.CaseId}/{resource}";

    private static object OneParty(Guid? partyId = null, string name = "Synthetic person") => new
    {
        parties = new[]
        {
            new
            {
                partyId,
                fullName = name,
                mobile = "09120000000",
                side = "InjuredParty",
                roles = new[] { "Driver", "Owner" },
            },
        },
    };

    private static object OnePolicy() => new
    {
        policies = new[]
        {
            new
            {
                side = "AtFaultParty",
                coverage = "ThirdParty",
                insurerName = "Synthetic insurer",
                policyNumber = "SYNTHETIC-1",
                validFrom = "2026-01-01",
                validTo = "2026-12-31",
            },
        },
    };

    [Fact]
    public async Task Parties_AreStored_ReadBack_Versioned_AndAudited()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string before = await s.Data.ETagAsync(s.Data.A);

        using HttpResponseMessage stored = await client.PutIfMatchAsync(Url(s.Data.A, Parties), OneParty(), before);

        Assert.Equal(HttpStatusCode.OK, stored.StatusCode);
        Assert.NotEqual(before, stored.Headers.ETag!.Tag);
        using HttpResponseMessage read = await client.GetAsync(Url(s.Data.A, Parties), Cancel);
        Assert.Equal(stored.Headers.ETag, read.Headers.ETag);
        string body = await read.Content.ReadAsStringAsync(Cancel);
        Assert.Equal(await stored.Content.ReadAsStringAsync(Cancel), body);
        Guid partyId = JsonDocument.Parse(body).RootElement.GetProperty("parties")[0].GetProperty("partyId").GetGuid();

        // The same party again keeps its identifier and replaces its content.
        using HttpResponseMessage changed = await client.PutIfMatchAsync(
            Url(s.Data.A, Parties), OneParty(partyId, "Synthetic changed"), read.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        JsonElement party = (await ReadBodyAsync(changed)).GetProperty("parties")[0];
        Assert.Equal(partyId, party.GetProperty("partyId").GetGuid());
        Assert.Equal("Synthetic changed", party.GetProperty("fullName").GetString());

        List<AuditEnvelope> audit = [.. (await s.Data.AuditAsync(s.Data.A))
            .Where(x => x.ActionCode == "Case.ReplaceParties")];
        Assert.Equal(2, audit.Count);
        Assert.All(audit, x => Assert.Equal(s.Data.A.CaseId, x.ResourceId));
        Assert.Equal(2, (await s.Data.HistoryAsync(s.Data.A.CaseId)).Count(x => x.ChangeKind == "PartiesReplaced"));
        Assert.Equal(2, (await s.Data.OutboxAsync(s.Data.A)).Count(x => x.EventType == "Case.PartiesReplaced"));

        string historyPath = Url(s.Data.A, "history");
        using HttpResponseMessage history = await client.GetAsync(historyPath, Cancel);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        JsonElement[] changes = [.. (await ReadBodyAsync(history)).GetProperty("items").EnumerateArray()];
        Assert.Equal(2, changes.Count(x => x.GetProperty("changeKind").GetString() == "PartiesReplaced"));
        Assert.All(changes, x => Assert.False(x.TryGetProperty("beforeAfterFacts", out _)));

        using HttpClient other = await s.SignedInAsync(s.Data.B);
        using HttpResponseMessage foreignHistory = await other.GetAsync(historyPath, Cancel);
        await AssertProblemAsync(foreignHistory, HttpStatusCode.NotFound, "resource_unavailable");
    }

    [Fact]
    public async Task Policies_AreStored_ReadBack_AndAudited()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);

        using HttpResponseMessage stored = await client.PutIfMatchAsync(
            Url(s.Data.A, Policies), OnePolicy(), await s.Data.ETagAsync(s.Data.A));

        Assert.Equal(HttpStatusCode.OK, stored.StatusCode);
        using HttpResponseMessage read = await client.GetAsync(Url(s.Data.A, Policies), Cancel);
        JsonElement policy = (await ReadBodyAsync(read)).GetProperty("policies")[0];
        Assert.Equal("AtFaultParty", policy.GetProperty("side").GetString());
        Assert.Equal("2026-12-31", policy.GetProperty("validTo").GetString());
        Assert.Single(
            await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Case.ReplaceInsurancePolicies");

        using HttpResponseMessage cleared = await client.PutIfMatchAsync(
            Url(s.Data.A, Policies), new { policies = Array.Empty<object>() }, stored.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Equal(0, (await ReadBodyAsync(cleared)).GetProperty("policies").GetArrayLength());
    }

    [Theory]
    [InlineData(Parties)]
    [InlineData(Policies)]
    public async Task AnotherBrokerage_CanNeitherReadNorChange(string resource)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient other = await s.SignedInAsync(s.Data.B);
        string version = await s.Data.ETagAsync(s.Data.A);

        using HttpResponseMessage read = await other.GetAsync(Url(s.Data.A, resource), Cancel);
        using HttpResponseMessage change = await other.PutIfMatchAsync(
            Url(s.Data.A, resource), resource == Parties ? OneParty() : OnePolicy(), version);

        await AssertProblemAsync(read, HttpStatusCode.NotFound, "resource_unavailable");
        await AssertProblemAsync(change, HttpStatusCode.NotFound, "resource_unavailable");
        Assert.Equal(version, await s.Data.ETagAsync(s.Data.A));
        Assert.DoesNotContain(
            await s.Data.AuditAsync(s.Data.B), x => x.ActionCode.StartsWith("Case.Replace", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Parties)]
    [InlineData(Policies)]
    public async Task ARoleWithoutTheRight_IsDenied(string resource)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        await s.Data.RevokeRolesAsync(s.Data.A.Broker);
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Operator, TenantOperations.ReadCase);
        string version = await s.Data.ETagAsync(s.Data.A);

        using HttpResponseMessage read = await client.GetAsync(Url(s.Data.A, resource), Cancel);
        using HttpResponseMessage change = await client.PutIfMatchAsync(
            Url(s.Data.A, resource), resource == Parties ? OneParty() : OnePolicy(), version);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        await AssertProblemAsync(change, HttpStatusCode.Forbidden, "permission_denied");
        Assert.Equal(version, await s.Data.ETagAsync(s.Data.A));
    }

    [Theory]
    [InlineData(Parties)]
    [InlineData(Policies)]
    public async Task AStaleOrMissingETag_ChangesNothing(string resource)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        object body = resource == Parties ? OneParty() : OnePolicy();
        string old = await s.Data.ETagAsync(s.Data.A);
        using HttpResponseMessage first = await client.PutIfMatchAsync(Url(s.Data.A, resource), body, old);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        using HttpResponseMessage stale = await client.PutIfMatchAsync(Url(s.Data.A, resource), body, old);
        using HttpResponseMessage missing = await client.PutIfMatchAsync(Url(s.Data.A, resource), body);

        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");
        await AssertProblemAsync(missing, HttpStatusCode.PreconditionRequired, "precondition_required");
        Assert.Equal(first.Headers.ETag!.Tag, await s.Data.ETagAsync(s.Data.A));
    }

    [Fact]
    public async Task InvalidContent_Is400_AndChangesNothing()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string version = await s.Data.ETagAsync(s.Data.A);

        object[] refused =
        [
            new { },
            OneParty(Guid.NewGuid()),
            // The seeded case has no vehicle.
            new { parties = new[] { new { roles = new[] { "Driver" }, vehiclePosition = 1 } } },
        ];
        foreach (object body in refused)
        {
            using HttpResponseMessage response =
                await client.PutIfMatchAsync(Url(s.Data.A, Parties), body, version);
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_request");
        }

        using HttpResponseMessage policies = await client.PutIfMatchAsync(Url(s.Data.A, Policies), new { }, version);
        await AssertProblemAsync(policies, HttpStatusCode.BadRequest, "invalid_request");
        Assert.Equal(version, await s.Data.ETagAsync(s.Data.A));
    }

    [Fact]
    public async Task RemovingAReferencedVehicleRequiresAnExplicitPartyChange()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string factsPath = Url(s.Data.A, "accident-facts");
        var firstVehicle = new { vehicleModel = "Synthetic first model" };
        var secondVehicle = new { vehicleModel = "Synthetic second model" };
        using HttpResponseMessage twoVehicles = await client.PutIfMatchAsync(
            factsPath, new { vehicles = new[] { firstVehicle, secondVehicle } }, await s.Data.ETagAsync(s.Data.A));
        Assert.Equal(HttpStatusCode.OK, twoVehicles.StatusCode);

        string partiesPath = Url(s.Data.A, Parties);
        using HttpResponseMessage linked = await client.PutIfMatchAsync(partiesPath,
            new { parties = new[] { new { roles = new[] { "Driver" }, vehiclePosition = 2 } } }, twoVehicles.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        string version = linked.Headers.ETag!.Tag;
        Guid partyId = (await ReadBodyAsync(linked)).GetProperty("parties")[0].GetProperty("partyId").GetGuid();
        var oneVehicle = new { vehicles = new[] { firstVehicle } };

        using HttpResponseMessage blocked = await client.PutIfMatchAsync(factsPath, oneVehicle, version);
        await AssertProblemAsync(blocked, HttpStatusCode.Conflict, "party_vehicle_missing");
        using HttpResponseMessage unchanged = await client.GetAsync(partiesPath, Cancel);
        Assert.Equal(version, unchanged.Headers.ETag!.Tag);
        JsonElement party = (await ReadBodyAsync(unchanged)).GetProperty("parties")[0];
        Assert.Equal(partyId, party.GetProperty("partyId").GetGuid());
        Assert.Equal(2, party.GetProperty("vehiclePosition").GetInt32());

        using HttpResponseMessage unlinked = await client.PutIfMatchAsync(partiesPath, OneParty(partyId), version);
        Assert.Equal(HttpStatusCode.OK, unlinked.StatusCode);
        using HttpResponseMessage reduced = await client.PutIfMatchAsync(factsPath, oneVehicle, unlinked.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.OK, reduced.StatusCode);
        Assert.Equal(1, (await ReadBodyAsync(reduced)).GetProperty("vehicles").GetArrayLength());
    }

    [Fact]
    public async Task ACaseThatIsNeitherDraftNorOpen_IsNotEditable()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET State = 'Cancelled' WHERE CaseId = @id", s.Data.A.CaseId);

        using HttpResponseMessage response = await client.PutIfMatchAsync(
            Url(s.Data.A, Parties), OneParty(), await s.Data.ETagAsync(s.Data.A));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "case_not_editable");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFailureAfterTheAuditOrOutbox_RollsEverythingBack(bool atAudit)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage first = await client.PutIfMatchAsync(
            Url(s.Data.A, Parties), OneParty(), await s.Data.ETagAsync(s.Data.A));
        string version = first.Headers.ETag!.Tag;
        int audits = (await s.Data.AuditAsync(s.Data.A)).Count;
        s.Faults.AfterAudit = atAudit;
        s.Faults.AfterOutbox = !atAudit;

        using HttpResponseMessage failed = await client.PutIfMatchAsync(
            Url(s.Data.A, Parties), new { parties = Array.Empty<object>() }, version);

        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.Equal(version, await s.Data.ETagAsync(s.Data.A));
        Assert.Equal(audits, (await s.Data.AuditAsync(s.Data.A)).Count);
        await using CaseDbContext cases = CaseDbContext.Create(schema.RequireConnectionString());
        Assert.Equal(
            1, await cases.CaseParties.IgnoreQueryFilters().CountAsync(x => x.CaseId == s.Data.A.CaseId, Cancel));
    }

    /// <summary>The data step for roles made before Case.UpdateDetails existed.</summary>
    [Fact]
    public async Task TheGrantStep_GivesTheRightToRolesThatMayUpdateDrafts_Only()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        await s.Data.RevokeRolesAsync(s.Data.A.Broker);
        await s.Data.RevokeRolesAsync(s.Data.B.Broker);
        // Organization A: may update drafts. Organization B: may only read.
        await using (OrgDbContext org = OrgDbContext.Create(schema.RequireConnectionString()))
        {
            await org.RolePermissions
                .Where(x => x.OrganizationId == s.Data.A.Broker.OrganizationId
                    || x.OrganizationId == s.Data.B.Broker.OrganizationId)
                .ExecuteDeleteAsync(Cancel);
            await org.Permissions
                .Where(x => (x.OrganizationId == s.Data.A.Broker.OrganizationId
                    || x.OrganizationId == s.Data.B.Broker.OrganizationId)
                    && x.OperationCode == TenantOperations.UpdateCaseDetails.Code)
                .ExecuteDeleteAsync(Cancel);
        }

        await s.Data.GrantRoleAsync(
            s.Data.A.Broker, RoleTypes.Broker, TenantOperations.ReadCase, TenantOperations.UpdateDraftCase);
        await s.Data.GrantRoleAsync(s.Data.B.Broker, RoleTypes.Broker, TenantOperations.ReadCase);

        await using (OrgDbContext org = OrgDbContext.Create(schema.RequireConnectionString()))
        {
            await org.Database.ExecuteSqlRawAsync(GrantCaseUpdateDetails.GrantSql, Cancel);
            await org.Database.ExecuteSqlRawAsync(GrantCaseUpdateDetails.GrantSql, Cancel);
        }

        using HttpClient asA = await s.SignedInAsync(s.Data.A);
        using HttpClient asB = await s.SignedInAsync(s.Data.B);
        using HttpResponseMessage allowed = await asA.PutIfMatchAsync(
            Url(s.Data.A, Parties), OneParty(), await s.Data.ETagAsync(s.Data.A));
        using HttpResponseMessage denied = await asB.PutIfMatchAsync(
            Url(s.Data.B, Parties), OneParty(), await s.Data.ETagAsync(s.Data.B));

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "permission_denied");
    }

    private sealed class Scenario(TwoTenants data, ApiTestHost host, Faults faults) : IAsyncDisposable
    {
        internal TwoTenants Data => data;

        internal Faults Faults => faults;

        internal static async Task<Scenario> StartAsync(SqlSchemaFixture schema)
        {
            string connectionString = schema.RequireConnectionString();
            TwoTenants data = await TwoTenants.SeedAsync(connectionString);
            Faults faults = new();
            ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString)
            {
                ConfigureServices = faults.Register,
            });
            return new Scenario(data, host, faults);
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
