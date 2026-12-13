using System.Net;
using InsuranceClaims.Modules.Org.Contracts;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlClaimDraftTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BrokerCanKeepMultipleDrafts_WithTenantIsolationVersionChecksAndAtomicAudit()
    {
        string connectionString = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString));
        foreach (SeededTenant tenant in new[] { data.A, data.B })
        {
            await data.GrantRoleAsync(tenant.Broker, RoleTypes.Broker, TenantOperations.ReadClaimDrafts, TenantOperations.ManageClaimDrafts);
            await data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET State = 'Open' WHERE CaseId = @id", tenant.CaseId);
        }

        using HttpClient broker = await SignInAsync(host, data.A);
        using HttpClient outsider = await SignInAsync(host, data.B);
        string collection = $"/api/cases/{data.A.CaseId}/claims";
        const string Key = "synthetic-create-claim-1";
        using HttpResponseMessage created = await broker.PostWithKeyAsync(collection, new { }, Key);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        string version = created.Headers.ETag!.Tag;
        string path = created.Headers.Location!.OriginalString;

        using HttpResponseMessage foreign = await outsider.GetAsync(path, Cancel);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage foreignList = await outsider.GetAsync(collection, Cancel);
        await AssertProblemAsync(foreignList, HttpStatusCode.NotFound, "resource_unavailable");
        string destination = path + "/referral-destination";
        using HttpResponseMessage foreignOptions = await outsider.GetAsync(destination, Cancel);
        await AssertProblemAsync(foreignOptions, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage options = await broker.GetAsync(destination, Cancel);
        Assert.Equal(HttpStatusCode.OK, options.StatusCode);
        Assert.Equal(version, options.Headers.ETag!.Tag);
        Assert.Empty((await ReadBodyAsync(options)).GetProperty("availableInsurers").EnumerateArray());
        using HttpResponseMessage unverified = await broker.PutIfMatchAsync(destination,
            new { insurerOrganizationId = data.B.Broker.OrganizationId }, version);
        await AssertProblemAsync(unverified, HttpStatusCode.Conflict, "insurer_relationship_unavailable");
        using HttpResponseMessage noSuchParty = await broker.PutIfMatchAsync(path,
            new { claimKind = "Financial", recipientPartyId = Guid.NewGuid() }, version);
        await AssertProblemAsync(noSuchParty, HttpStatusCode.BadRequest, "invalid_request");
        using HttpResponseMessage noSuchReport = await broker.PutIfMatchAsync(path,
            new { claimKind = "Financial", assessmentAssignmentId = Guid.NewGuid(), assessmentReportVersion = 1 }, version);
        await AssertProblemAsync(noSuchReport, HttpStatusCode.BadRequest, "invalid_request");

        using HttpResponseMessage updated = await broker.PutIfMatchAsync(path, new { claimKind = "Financial" }, version);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.NotEqual(version, updated.Headers.ETag!.Tag);
        using HttpResponseMessage stale = await broker.PutIfMatchAsync(path, new { claimKind = "Bodily" }, version);
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");

        using HttpResponseMessage replayed = await broker.PostWithKeyAsync(collection, new { }, Key);
        Assert.Equal(HttpStatusCode.Created, replayed.StatusCode);
        Assert.Equal(path, replayed.Headers.Location!.OriginalString);
        Assert.Equal(version, replayed.Headers.ETag!.Tag);
        Assert.Equal("true", Assert.Single(replayed.Headers.GetValues("Idempotency-Replayed")));
        Assert.Equal(await created.Content.ReadAsStringAsync(Cancel), await replayed.Content.ReadAsStringAsync(Cancel));

        using HttpResponseMessage second = await broker.PostWithKeyAsync(collection, new { }, "synthetic-create-claim-2");
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.NotEqual(path, second.Headers.Location!.OriginalString);
        using HttpResponseMessage list = await broker.GetAsync(collection, Cancel);
        Assert.Equal(2, (await ReadBodyAsync(list)).GetProperty("items").GetArrayLength());
        using HttpResponseMessage detail = await broker.GetAsync(path, Cancel);
        Assert.Equal(updated.Headers.ETag, detail.Headers.ETag);
        Assert.Equal("Financial", (await ReadBodyAsync(detail)).GetProperty("claimKind").GetString());

        Assert.Equal(2, (await data.AuditAsync(data.A)).Count(x => x.ActionCode == "ClaimDraft.Create"));
        Assert.Single(await data.AuditAsync(data.A), x => x.ActionCode == "ClaimDraft.Update");
        Assert.Single(await data.OutboxAsync(data.A), x => x.EventType == "ClaimDraftUpdated");
        await data.RevokeRolesAsync(data.A.Broker);
        await data.GrantRoleAsync(data.A.Broker, RoleTypes.Operator, TenantOperations.ReadClaimDrafts, TenantOperations.ManageClaimDrafts);
        using HttpResponseMessage denied = await broker.GetAsync(path, Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "permission_denied");
    }

    private static Task<HttpClient> SignInAsync(ApiTestHost host, SeededTenant tenant) => host.SignedInAsync(
        tenant.Broker.AccountId, tenant.Broker.MembershipId, tenant.Broker.OrganizationId);
}
