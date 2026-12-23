using System.Data.Common;
using System.Data.SqlTypes;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Cfg.Persistence;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Api;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlPlatformOrganizationTests(SqlSchemaFixture schema)
{
    private const string EmptyVersion = "\"0\"";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OptionalFeatureChangesBindMfaAndVersionAndKeepTenantAudit()
    {
        const string feature = PlatformFeatureActions.InteractiveNeshanMap;
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            WithProviders = true,
            ConfigureServices = services => services.AddSingleton<IOptionalFeatureReadiness, TestFeatureReadiness>(),
        });
        var scope = data.A.Broker.OrganizationId;
        var other = data.B.Broker.OrganizationId;
        var path = $"/api/platform/feature-flags/{scope}/{feature}";
        await using var cfg = CfgDbContext.Create(connection);
        await data.GrantRoleAsync(data.A.Broker, RoleTypes.BrokerageAdmin, TenantOperations.ReadMembers);
        using var organization = await host.SignedInAsync(data.A.Broker.AccountId, data.A.Broker.MembershipId, scope);
        using var denied = await organization.GetAsync(path, Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");

        (Guid actor, _, HttpClient client) = await PlatformSignInAsync(host, connection);
        using var platform = client;
        var decision = Guid.NewGuid();
        var input = new { enabled = true, reason = "Rollout", decisionReference = decision };

        try
        {
            using var unknown = await platform.GetAsync($"/api/platform/feature-flags/{scope}/Audit", Cancel);
            await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "resource_unavailable");
            string pdf = $"/api/platform/feature-flags/{scope}/{PlatformFeatureActions.PdfReportExport}";
            await ExpectAsync(HttpStatusCode.Conflict, platform, HttpMethod.Put, pdf, input, EmptyVersion,
                problem: "feature_prerequisites_unavailable");

            var operation = PlatformFeatureActions.Prefix + feature;
            string otp = await FreshCodeAsync(host, platform, operation, scope, EmptyVersion);
            await ExpectAsync(HttpStatusCode.Forbidden, platform, HttpMethod.Put,
                $"/api/platform/feature-flags/{other}/{feature}", input, EmptyVersion, otp, "fresh_mfa_required");
            using var changed = await SendAsync(platform, HttpMethod.Put, path, input, EmptyVersion, otp);
            string tag = await RequireVersionAsync(changed, HttpStatusCode.OK);
            Assert.True((await ReadBodyAsync(changed)).GetProperty("effective").GetBoolean());
            await ExpectAsync(HttpStatusCode.PreconditionFailed, platform, HttpMethod.Put, path, input,
                EmptyVersion, otp, "stale_version");

            using var unaffected = await platform.GetAsync($"/api/platform/feature-flags/{other}/{feature}", Cancel);
            Assert.False((await ReadBodyAsync(unaffected)).GetProperty("effective").GetBoolean());

            host.Clock.Advance(TimeSpan.FromMinutes(2));
            string disableCode = await FreshCodeAsync(host, platform, operation, scope, tag);
            using var disabled = await SendAsync(platform, HttpMethod.Put, path,
                new { enabled = false, reason = "Operational", decisionReference = Guid.NewGuid() }, tag, disableCode);
            Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
            Assert.False((await ReadBodyAsync(disabled)).GetProperty("effective").GetBoolean());

            using var history = await platform.GetAsync(path + "/history", Cancel);
            var revisions = (await ReadBodyAsync(history)).GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(2, revisions.Length);
            Assert.True(revisions[0].GetProperty("previousValue").GetBoolean());
            Assert.Equal(decision, revisions[1].GetProperty("decisionReference").GetGuid());
            Assert.Equal(actor, revisions[1].GetProperty("actorAccountId").GetGuid());
            await using AudDbContext audit = AudDbContext.Create(connection);
            Assert.Equal(2, await audit.AuditEnvelopes.IgnoreQueryFilters().CountAsync(x =>
                x.ActionCode == operation && x.ResourceId == scope && x.ActorAccountId == actor, Cancel));
        }
        finally
        {
            await cfg.FeatureRevisions.Where(x => x.ScopeId == scope || x.ScopeId == other).ExecuteDeleteAsync(Cancel);
        }
    }

    private sealed class TestFeatureReadiness : IOptionalFeatureReadiness
    {
        public bool IsReady(string feature) => feature == PlatformFeatureActions.InteractiveNeshanMap;
    }

    [Fact]
    public async Task RolePermissionCatalogPagesTheRequestedPolicyVersionAndAuditsEachRead()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        await using OrgDbContext org = OrgDbContext.Create(connection);
        Broker target = data.A.Broker;
        Broker other = data.B.Broker;
        OrganizationRole role = new()
        {
            RoleId = Guid.NewGuid(), OrganizationId = target.OrganizationId,
            RoleTypeCode = RoleTypes.Assessor, RoleState = "Active", RolePolicyVersion = 3,
        };
        OrganizationRole emptyRole = new()
        {
            RoleId = Guid.NewGuid(), OrganizationId = target.OrganizationId,
            RoleTypeCode = RoleTypes.Operator, RoleState = "Retired", RolePolicyVersion = 1,
        };
        DateTimeOffset expiry = host.Clock.GetUtcNow().AddDays(-1);
        PlatformRolePermission[] expected = Enumerable.Range(0, 51).Select(index => new PlatformRolePermission(
            Guid.NewGuid(), $"Synthetic.RoleCatalog.{index / 2:D2}", index % 3 == 0 ? "Organization" : "Membership",
            index % 2 + 7, index % 2 == 0, index == 0 ? expiry : null))
            .OrderBy(x => x.OperationCode, StringComparer.Ordinal)
            .ThenBy(x => x.PermittedResourceKind, StringComparer.Ordinal)
            .ThenBy(x => x.PermissionPolicyVersion).ToArray();

        org.AddRange(role, emptyRole);
        org.AddRange(expected.Select(x => new Permission
        {
            PermissionId = x.PermissionId, OrganizationId = target.OrganizationId,
            OperationCode = x.OperationCode, PermittedResourceKind = x.PermittedResourceKind,
            PermissionPolicyVersion = x.PermissionPolicyVersion, DelegationEligible = x.DelegationEligible,
        }));
        org.AddRange(expected.Select(x => new RolePermission
        {
            RolePermissionId = Guid.NewGuid(), OrganizationId = target.OrganizationId,
            RoleId = role.RoleId, RoleVersion = role.RolePolicyVersion, PermissionId = x.PermissionId,
            EffectiveUntil = x.EffectiveUntil,
        }));
        org.Add(new RolePermission
        {
            RolePermissionId = Guid.NewGuid(), OrganizationId = target.OrganizationId,
            RoleId = role.RoleId, RoleVersion = role.RolePolicyVersion - 1, PermissionId = expected[0].PermissionId,
        });
        await org.SaveChangesAsync(Cancel);

        string path = PathOf(target.OrganizationId) + $"/roles/{role.RoleId}/permissions";
        await data.GrantRoleAsync(target, RoleTypes.BrokerageAdmin, TenantOperations.ReadMembers);
        using HttpClient administrator = await host.SignedInAsync(target.AccountId, target.MembershipId, target.OrganizationId);
        using HttpResponseMessage denied = await administrator.GetAsync(path, Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        (Guid actor, _, HttpClient browser) = await PlatformSignInAsync(host, connection);
        using var platform = browser;

        using HttpResponseMessage mismatch = await platform.GetAsync(
            PathOf(other.OrganizationId) + $"/roles/{role.RoleId}/permissions", Cancel);
        await AssertProblemAsync(mismatch, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage missing = await platform.GetAsync(
            PathOf(target.OrganizationId) + $"/roles/{Guid.NewGuid()}/permissions", Cancel);
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "resource_unavailable");

        using HttpResponseMessage first = await platform.GetAsync(path, Cancel);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True(first.Headers.CacheControl?.NoStore);
        JsonElement firstPage = await ReadBodyAsync(first);
        Assert.Equal(target.OrganizationId, firstPage.GetProperty("organizationId").GetGuid());
        Assert.Equal(role.RoleId, firstPage.GetProperty("roleId").GetGuid());
        Assert.Equal(role.RoleTypeCode, firstPage.GetProperty("roleTypeCode").GetString());
        Assert.Equal(role.RoleState, firstPage.GetProperty("roleState").GetString());
        Assert.Equal(role.RolePolicyVersion, firstPage.GetProperty("rolePolicyVersion").GetInt32());
        Assert.Equal(2, firstPage.GetProperty("nextPage").GetInt32());
        Assert.Equal(50, firstPage.GetProperty("items").GetArrayLength());

        using HttpResponseMessage second = await platform.GetAsync(path + "?page=2", Cancel);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        JsonElement secondPage = await ReadBodyAsync(second);
        Assert.Equal(JsonValueKind.Null, secondPage.GetProperty("nextPage").ValueKind);
        Assert.Single(secondPage.GetProperty("items").EnumerateArray());
        var returned = firstPage.GetProperty("items").EnumerateArray().Concat(secondPage.GetProperty("items").EnumerateArray())
            .Select(x => x.Deserialize<PlatformRolePermission>(JsonSerializerOptions.Web));
        Assert.Equal(expected, returned);

        using HttpResponseMessage empty = await platform.GetAsync(
            PathOf(target.OrganizationId) + $"/roles/{emptyRole.RoleId}/permissions", Cancel);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        JsonElement emptyPage = await ReadBodyAsync(empty);
        Assert.Equal("Retired", emptyPage.GetProperty("roleState").GetString());
        Assert.Empty(emptyPage.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, emptyPage.GetProperty("nextPage").ValueKind);

        await using AudDbContext audit = AudDbContext.Create(connection);
        AuditEnvelope[] observations = await audit.AuditEnvelopes.IgnoreQueryFilters()
            .Where(x => x.ActionCode == "PlatformOrganization.ReadRolePermissions"
                && (x.ActorAccountId == actor || x.ResourceId == role.RoleId))
            .ToArrayAsync(Cancel);
        Assert.Equal(3, observations.Length);
        Assert.Equal(2, observations.Count(x => x.ResourceId == role.RoleId));
        Assert.Single(observations, x => x.ResourceId == emptyRole.RoleId);
        Assert.Equal(3, observations.Select(x => x.CorrelationId).Distinct().Count());
        Assert.All(observations, x =>
        {
            Assert.Equal(actor, x.ActorAccountId);
            Assert.Equal(target.TenantId, x.OwnerTenantId);
            Assert.Equal("OrganizationRole", x.ResourceKind);
            Assert.Equal("B", x.EvidenceClass);
            Assert.Equal("SensitiveAccess", x.AuditKind);
            Assert.False(string.IsNullOrWhiteSpace(x.CorrelationId));
        });
    }

    [Fact]
    public async Task MembershipDirectoryScopesCurrentRolesAndAccountsAndAuditsEachPage()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        await using OrgDbContext org = OrgDbContext.Create(connection);
        Broker target = data.A.Broker;
        Broker other = data.B.Broker;
        (Guid memberAccountId, string login, _) = await EnrollAsync(host, connection);
        DateTimeOffset now = host.Clock.GetUtcNow();
        Membership identified = new()
        {
            MembershipId = Guid.NewGuid(), OrganizationId = target.OrganizationId, AccountId = memberAccountId,
            MembershipState = "Active", EffectiveFrom = now.AddDays(-1),
        };
        Membership[] inactive = Enumerable.Range(0, 49).Select(index => new Membership
        {
            MembershipId = Guid.NewGuid(), OrganizationId = target.OrganizationId, AccountId = other.AccountId,
            MembershipState = "Inactive", EffectiveFrom = index == 0 ? null : now.AddDays(-4),
            EffectiveUntil = index == 0 ? null : now.AddDays(-3),
        }).ToArray();
        org.Add(identified);
        org.AddRange(inactive);
        await org.SaveChangesAsync(Cancel);
        Membership original = await org.Memberships.AsNoTracking().SingleAsync(x => x.MembershipId == target.MembershipId, Cancel);

        Broker enrolled = new(identified.AccountId, target.OrganizationId, target.TenantId, identified.MembershipId);
        await data.GrantRoleAsync(enrolled, RoleTypes.Broker);
        await data.RevokeRolesAsync(enrolled);
        await data.GrantRoleAsync(enrolled, RoleTypes.Operator);
        await data.GrantRoleAsync(enrolled, RoleTypes.Assessor);
        await data.GrantRoleAsync(target, RoleTypes.BrokerageAdmin, TenantOperations.ReadMembers);
        await data.GrantRoleAsync(other, RoleTypes.Operator);

        string path = PathOf(target.OrganizationId) + "/memberships";
        using HttpClient administrator = await host.SignedInAsync(target.AccountId, target.MembershipId, target.OrganizationId);
        using HttpResponseMessage denied = await administrator.GetAsync(path, Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        (Guid actor, _, HttpClient browser) = await PlatformSignInAsync(host, connection);
        using var platform = browser;

        using HttpResponseMessage first = await platform.GetAsync(path, Cancel);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True(first.Headers.CacheControl?.NoStore);
        JsonElement firstPage = await ReadBodyAsync(first);
        Assert.Equal(2, firstPage.GetProperty("nextPage").GetInt32());
        Assert.Equal(50, firstPage.GetProperty("items").GetArrayLength());
        using HttpResponseMessage second = await platform.GetAsync(path + "?page=2", Cancel);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        JsonElement secondPage = await ReadBodyAsync(second);
        Assert.Equal(JsonValueKind.Null, secondPage.GetProperty("nextPage").ValueKind);
        Assert.Single(secondPage.GetProperty("items").EnumerateArray());

        JsonElement[] rows = firstPage.GetProperty("items").EnumerateArray().Concat(secondPage.GetProperty("items").EnumerateArray()).ToArray();
        PlatformOrganizationMembership[] returned = rows
            .Select(x => x.Deserialize<PlatformOrganizationMembership>(JsonSerializerOptions.Web)!).ToArray();
        Membership[] expected = inactive.Append(identified).Append(original)
            .OrderBy(x => x.EffectiveFrom).ThenBy(x => new SqlGuid(x.MembershipId)).ToArray();
        Assert.Equal(expected.Select(x => x.MembershipId), returned.Select(x => x.MembershipId));
        foreach ((Membership stored, PlatformOrganizationMembership item) in expected.Zip(returned))
        {
            Assert.Equal(stored.AccountId, item.AccountId);
            Assert.Equal(stored.MembershipState, item.State);
            Assert.Equal(stored.EffectiveFrom, item.EffectiveFrom);
            Assert.Equal(stored.EffectiveUntil, item.EffectiveUntil);
        }
        Assert.All(rows, row => Assert.Equal(7, row.EnumerateObject().Count()));
        Assert.All(returned.Where(x => x.AccountId == other.AccountId), sharedAccountMembership =>
        {
            Assert.Empty(sharedAccountMembership.Roles);
            Assert.Null(sharedAccountMembership.LoginIdentifier);
        });
        PlatformOrganizationMembership granted = Assert.Single(returned, x => x.MembershipId == identified.MembershipId);
        Assert.Equal(login, granted.LoginIdentifier);
        Assert.Equal(new[] { RoleTypes.Assessor, RoleTypes.Operator }, granted.Roles);
        Assert.Equal(new[] { RoleTypes.Broker, RoleTypes.BrokerageAdmin },
            Assert.Single(returned, x => x.MembershipId == target.MembershipId).Roles);

        using HttpResponseMessage empty = await platform.GetAsync(path + "?page=3", Cancel);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Empty((await ReadBodyAsync(empty)).GetProperty("items").EnumerateArray());
        using HttpResponseMessage missing = await platform.GetAsync(PathOf(Guid.NewGuid()) + "/memberships", Cancel);
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "resource_unavailable");

        await using AudDbContext audit = AudDbContext.Create(connection);
        AuditEnvelope[] observations = await audit.AuditEnvelopes.IgnoreQueryFilters()
            .Where(x => x.ActionCode == "PlatformOrganization.ListMemberships"
                && (x.ResourceId == target.OrganizationId || x.ActorAccountId == actor))
            .ToArrayAsync(Cancel);
        Assert.Equal(3, observations.Length);
        Assert.Equal(3, observations.Select(x => x.CorrelationId).Distinct().Count());
        Assert.All(observations, x =>
        {
            Assert.Equal(actor, x.ActorAccountId);
            Assert.Equal(target.OrganizationId, x.ResourceId);
            Assert.Equal(target.TenantId, x.OwnerTenantId);
            Assert.Equal("Organization", x.ResourceKind);
            Assert.Equal("B", x.EvidenceClass);
            Assert.Equal("SensitiveAccess", x.AuditKind);
            Assert.False(string.IsNullOrWhiteSpace(x.CorrelationId));
        });
    }

    [Fact]
    public async Task AccessHistoryPagesOnlyTheRequestedOrganizationsDecisionsAndAuditsEachRead()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        (Guid actor, _, HttpClient browser) = await PlatformSignInAsync(host, connection);
        using var platform = browser;
        Broker target = data.A.Broker;
        Broker other = data.B.Broker;
        Guid missing = Guid.NewGuid();
        string path = PathOf(target.OrganizationId) + "/access-history";
        DateTimeOffset now = host.Clock.GetUtcNow();

        await using OrgDbContext org = OrgDbContext.Create(connection);
        byte[] version = await org.Organizations.Where(x => x.OrganizationId == target.OrganizationId)
            .Select(x => x.RowVersion).SingleAsync(Cancel);
        OrganizationAccessChange[] decisions = Enumerable.Range(0, 52).Select(index => new OrganizationAccessChange
        {
            OrganizationId = target.OrganizationId,
            ChangeId = new Guid(index + 1, 0, 0, new byte[8]),
            AccessState = index % 2 == 0 ? "Suspended" : "Active",
            SuspensionKind = "Commercial",
            DecisionReference = Guid.NewGuid(),
            ActorAccountId = actor,
            OccurredAt = now.AddMinutes((index == 1 ? 2 : index) - 60),
            OrganizationVersion = version,
        }).ToArray();
        org.OrganizationAccessChanges.AddRange(decisions);
        org.OrganizationAccessChanges.Add(new OrganizationAccessChange
        {
            OrganizationId = other.OrganizationId,
            ChangeId = Guid.NewGuid(),
            AccessState = "Suspended",
            SuspensionKind = "Security",
            DecisionReference = Guid.NewGuid(),
            ActorAccountId = actor,
            OccurredAt = now.AddMinutes(-1),
            OrganizationVersion = await org.Organizations.Where(x => x.OrganizationId == other.OrganizationId)
                .Select(x => x.RowVersion).SingleAsync(Cancel),
        });
        await org.SaveChangesAsync(Cancel);

        using HttpResponseMessage detail = await platform.GetAsync(PathOf(target.OrganizationId), Cancel);
        string originalTag = await RequireVersionAsync(detail, HttpStatusCode.OK);
        await data.GrantRoleAsync(other, RoleTypes.BrokerageAdmin);
        using HttpClient admin = await host.SignedInAsync(other.AccountId, other.MembershipId, other.OrganizationId);
        using HttpClient member = await host.SignedInAsync(target.AccountId, target.MembershipId, target.OrganizationId);
        using HttpResponseMessage memberRead = await member.GetAsync(path, Cancel);
        await AssertProblemAsync(memberRead, HttpStatusCode.Forbidden, "access_denied");
        foreach (Guid id in new[] { target.OrganizationId, other.OrganizationId, missing })
        {
            using HttpResponseMessage denied = await admin.GetAsync(PathOf(id) + "/access-history", Cancel);
            await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        }

        using HttpResponseMessage first = await platform.GetAsync(path, Cancel);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True(first.Headers.CacheControl?.NoStore);
        JsonElement firstPage = await ReadBodyAsync(first);
        Assert.Equal(2, firstPage.GetProperty("nextPage").GetInt32());
        using HttpResponseMessage second = await platform.GetAsync(path + "?page=2", Cancel);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        JsonElement secondPage = await ReadBodyAsync(second);
        Assert.Equal(JsonValueKind.Null, secondPage.GetProperty("nextPage").ValueKind);
        Assert.Equal(50, firstPage.GetProperty("items").GetArrayLength());
        Assert.Equal(2, secondPage.GetProperty("items").GetArrayLength());
        JsonElement[] returned = firstPage.GetProperty("items").EnumerateArray()
            .Concat(secondPage.GetProperty("items").EnumerateArray()).ToArray();
        foreach ((OrganizationAccessChange expected, JsonElement actual) in decisions.Reverse().Zip(returned))
        {
            Assert.Equal(expected.ChangeId, actual.GetProperty("changeId").GetGuid());
            Assert.Equal(expected.AccessState, actual.GetProperty("accessState").GetString());
            Assert.Equal(expected.SuspensionKind, actual.GetProperty("suspensionKind").GetString());
            Assert.Equal(expected.DecisionReference, actual.GetProperty("decisionReference").GetGuid());
            Assert.Equal(expected.ActorAccountId, actual.GetProperty("actorAccountId").GetGuid());
            Assert.Equal(expected.OccurredAt, actual.GetProperty("occurredAt").GetDateTimeOffset());
            Assert.Equal(TimeSpan.Zero, actual.GetProperty("occurredAt").GetDateTimeOffset().Offset);
            Assert.Equal(6, actual.EnumerateObject().Count());
        }

        using HttpResponseMessage empty = await platform.GetAsync(path + "?page=3", Cancel);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        JsonElement emptyPage = await ReadBodyAsync(empty);
        Assert.Empty(emptyPage.GetProperty("items").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, emptyPage.GetProperty("nextPage").ValueKind);

        using HttpResponseMessage invalidOrganization = await platform.GetAsync(PathOf(missing) + "/access-history", Cancel);
        await AssertProblemAsync(invalidOrganization, HttpStatusCode.NotFound, "resource_unavailable");

        using HttpResponseMessage after = await platform.GetAsync(PathOf(target.OrganizationId), Cancel);
        Assert.Equal(originalTag, await RequireVersionAsync(after, HttpStatusCode.OK));
        OrganizationAccessChange[] stored = await org.OrganizationAccessChanges.AsNoTracking()
            .Where(x => x.OrganizationId == target.OrganizationId).ToArrayAsync(Cancel);
        Assert.Equivalent(decisions, stored, strict: true);

        await using AudDbContext audit = AudDbContext.Create(connection);
        AuditEnvelope[] observations = await audit.AuditEnvelopes.IgnoreQueryFilters()
            .Where(x => x.ActionCode == "PlatformOrganization.ReadAccessHistory"
                && (x.ActorAccountId == actor || x.ResourceId == target.OrganizationId || x.ResourceId == other.OrganizationId))
            .ToArrayAsync(Cancel);
        Assert.Equal(3, observations.Length);
        Assert.Equal(3, observations.Select(x => x.CorrelationId).Distinct().Count());
        DateTimeOffset checkedAt = host.Clock.GetUtcNow();
        Assert.All(observations, observation =>
        {
            Assert.Equal("B", observation.EvidenceClass);
            Assert.Equal("SensitiveAccess", observation.AuditKind);
            Assert.Equal("Succeeded", observation.OutcomeCode);
            Assert.Equal(actor, observation.ActorAccountId);
            Assert.Equal("Organization", observation.ResourceKind);
            Assert.Equal(target.OrganizationId, observation.ResourceId);
            Assert.Equal(target.TenantId, observation.OwnerTenantId);
            Assert.Null(observation.ActingOrganizationId);
            Assert.InRange(observation.OccurredAt, now, checkedAt);
            Assert.Equal(TimeSpan.Zero, observation.OccurredAt.Offset);
            Assert.False(string.IsNullOrWhiteSpace(observation.CorrelationId));
        });
    }

    [Fact]
    public async Task SubscriptionHistoryRequiresBoundMfaAndDoesNotChangeOrganizationAccess()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        (Guid actor, _, HttpClient client) = await PlatformSignInAsync(host, connection);
        using var platform = client;
        Broker target = data.A.Broker;
        string organizationPath = PathOf(target.OrganizationId);
        string path = organizationPath + "/subscription";
        string otherPath = PathOf(data.B.Broker.OrganizationId) + "/subscription";
        using HttpClient staff = await host.SignedInAsync(target.AccountId, target.MembershipId, target.OrganizationId);
        using HttpResponseMessage organizationBefore = await platform.GetAsync(organizationPath, Cancel);
        string organizationVersion = await RequireVersionAsync(organizationBefore, HttpStatusCode.OK);

        using HttpResponseMessage empty = await platform.GetAsync(path, Cancel);
        Assert.Equal(EmptyVersion, await RequireVersionAsync(empty, HttpStatusCode.OK));
        Assert.Equal(0, (await ReadBodyAsync(empty)).GetProperty("items").GetArrayLength());
        DateTimeOffset end = host.Clock.GetUtcNow().AddDays(-1).ToOffset(TimeSpan.FromHours(3));
        var initial = new { periodStart = end.AddDays(-30), periodEnd = end, subscriptionStatus = "Recorded",
            decisionReference = Guid.NewGuid() };
        await ExpectAsync(HttpStatusCode.BadRequest, platform, HttpMethod.Post, path, initial with { periodStart = end },
            EmptyVersion, problem: "invalid_request");
        await ExpectAsync(HttpStatusCode.PreconditionRequired, platform, HttpMethod.Post, path, initial);
        await ExpectAsync(HttpStatusCode.Forbidden, platform, HttpMethod.Post, path, initial,
            EmptyVersion, problem: "fresh_mfa_required");

        string code = await FreshCodeAsync(host, platform, PlatformOrganizationAccess.RecordSubscription, target.OrganizationId, EmptyVersion);
        await ExpectAsync(HttpStatusCode.Forbidden, platform, HttpMethod.Post, otherPath, initial,
            EmptyVersion, code, "fresh_mfa_required");
        using HttpResponseMessage first = await SendAsync(platform, HttpMethod.Post, path, initial, EmptyVersion, code);
        string version = await RequireVersionAsync(first, HttpStatusCode.OK);
        JsonElement firstRecord = await ReadBodyAsync(first);
        Assert.Equal(1, firstRecord.GetProperty("versionNumber").GetInt32());
        DateTimeOffset storedEnd = firstRecord.GetProperty("periodEnd").GetDateTimeOffset();
        Assert.Equal(end, storedEnd);
        Assert.Equal(TimeSpan.Zero, storedEnd.Offset);
        await ExpectAsync(HttpStatusCode.PreconditionFailed, platform, HttpMethod.Post, path, initial, EmptyVersion, code, "stale_version");

        var correction = initial with { subscriptionStatus = "Corrected", decisionReference = Guid.NewGuid() };
        string correctionCode = await FreshCodeAsync(host, platform, PlatformOrganizationAccess.RecordSubscription, target.OrganizationId, version);
        using HttpResponseMessage second = await SendAsync(platform, HttpMethod.Post, path, correction, version, correctionCode);
        string current = await RequireVersionAsync(second, HttpStatusCode.OK);
        Assert.NotEqual(version, current);

        using HttpResponseMessage history = await platform.GetAsync(path, Cancel);
        Assert.Equal(current, await RequireVersionAsync(history, HttpStatusCode.OK));
        JsonElement items = (await ReadBodyAsync(history)).GetProperty("items");
        Assert.Equal(new[] { correction.decisionReference, initial.decisionReference },
            items.EnumerateArray().Select(x => x.GetProperty("decisionReference").GetGuid()));
        using HttpResponseMessage older = await platform.GetAsync(path + "?beforeVersion=2", Cancel);
        Assert.Equal(HttpStatusCode.OK, older.StatusCode);
        Assert.Equal(1, Assert.Single((await ReadBodyAsync(older)).GetProperty("items").EnumerateArray())
            .GetProperty("versionNumber").GetInt32());
        using HttpResponseMessage other = await platform.GetAsync(otherPath, Cancel);
        Assert.Equal(EmptyVersion, await RequireVersionAsync(other, HttpStatusCode.OK));
        Assert.Equal(0, (await ReadBodyAsync(other)).GetProperty("items").GetArrayLength());

        using HttpResponseMessage organizationAfter = await platform.GetAsync(organizationPath, Cancel);
        Assert.Equal(organizationVersion, await RequireVersionAsync(organizationAfter, HttpStatusCode.OK));
        using HttpResponseMessage caseList = await staff.GetAsync("/api/cases", Cancel);
        Assert.Equal(HttpStatusCode.OK, caseList.StatusCode);
        await using AudDbContext audit = AudDbContext.Create(connection);
        Assert.Equal(2, await audit.AuditEnvelopes.IgnoreQueryFilters().CountAsync(x =>
            x.OwnerTenantId == target.TenantId && x.ActorAccountId == actor
            && x.ActionCode == PlatformOrganizationAccess.RecordSubscription, Cancel));
    }

    [Theory]
    [InlineData("Commercial")]
    [InlineData("Security")]
    public async Task SuspensionRevokesOnlyItsStaffSessionsAndRecoveryRequiresVerifiedApproval(string kind)
    {
        string connection = schema.RequireConnectionString();
        ReactivationVerifier verifier = new();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            WithProviders = true,
            ConfigureServices = services => services.AddSingleton<IOrganizationReactivationEvidence>(verifier),
        });
        (Guid actor, _, HttpClient browser) = await PlatformSignInAsync(host, connection);
        using var platform = browser;
        Broker target = data.A.Broker;
        Broker unrelated = data.B.Broker;
        using HttpClient staff = await host.SignedInAsync(target.AccountId, target.MembershipId, target.OrganizationId);
        using HttpClient other = await host.SignedInAsync(unrelated.AccountId, unrelated.MembershipId, unrelated.OrganizationId);
        string path = PathOf(target.OrganizationId);
        using HttpResponseMessage active = await platform.GetAsync(path, Cancel);
        string activeVersion = await RequireVersionAsync(active, HttpStatusCode.OK);
        string caseVersion = await data.ETagAsync(data.A);
        Guid suspensionDecision = Guid.NewGuid();
        object suspension = new { suspensionKind = kind, decisionReference = suspensionDecision };
        await ExpectAsync(HttpStatusCode.PreconditionRequired, platform, HttpMethod.Post, path + "/suspend", suspension);
        await ExpectAsync(HttpStatusCode.Forbidden, platform, HttpMethod.Post, path + "/suspend", suspension,
            activeVersion, problem: "fresh_mfa_required");

        string otp = await FreshCodeAsync(host, platform, PlatformOrganizationAccess.Suspend, target.OrganizationId, activeVersion);
        using HttpResponseMessage suspended = await SendAsync(platform, HttpMethod.Post, path + "/suspend", suspension, activeVersion, otp);
        string suspendedVersion = await RequireVersionAsync(suspended, HttpStatusCode.OK);
        Assert.Equal(kind, (await ReadBodyAsync(suspended)).GetProperty("suspensionKind").GetString());
        await ExpectAsync(HttpStatusCode.PreconditionFailed, platform, HttpMethod.Post, path + "/suspend", suspension,
            activeVersion, otp, "stale_version");
        using HttpResponseMessage denied = await staff.GetAsync("/api/cases", Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage allowed = await other.GetAsync("/api/cases", Cancel);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);

        await data.RevokeRolesAsync(target);
        Guid recoveryDecision = Guid.NewGuid();
        object recovery = new { decisionReference = recoveryDecision };
        string recoveryOtp = await FreshCodeAsync(host, platform, PlatformOrganizationAccess.Reactivate, target.OrganizationId, suspendedVersion);
        await ExpectAsync(HttpStatusCode.Conflict, platform, HttpMethod.Post, path + "/reactivate", recovery,
            suspendedVersion, recoveryOtp, "organization_reactivation_evidence_unavailable");
        verifier.Verified = (recoveryDecision, target.OrganizationId, suspendedVersion, kind, actor);
        recoveryOtp = await FreshCodeAsync(host, platform, PlatformOrganizationAccess.Reactivate, target.OrganizationId, suspendedVersion);
        using HttpResponseMessage recovered = await SendAsync(platform, HttpMethod.Post, path + "/reactivate", recovery,
            suspendedVersion, recoveryOtp);
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
        Assert.Equal("Active", (await ReadBodyAsync(recovered)).GetProperty("accessState").GetString());

        using HttpResponseMessage stillRevoked = await staff.GetAsync("/api/auth/session", Cancel);
        await AssertProblemAsync(stillRevoked, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpClient newStaff = await host.SignedInAsync(target.AccountId, target.MembershipId, target.OrganizationId);
        using HttpResponseMessage noRole = await newStaff.GetAsync("/api/cases", Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, noRole.StatusCode);
        Assert.Equal(caseVersion, await data.ETagAsync(data.A));

        await using OrgDbContext org = OrgDbContext.Create(connection);
        OrganizationAccessChange[] changes = await org.OrganizationAccessChanges.AsNoTracking()
            .Where(x => x.OrganizationId == target.OrganizationId).OrderBy(x => x.OccurredAt).ToArrayAsync(Cancel);
        Assert.Equal(new[] { suspensionDecision, recoveryDecision }, changes.Select(x => x.DecisionReference));
        Assert.All(changes, change => Assert.Equal(actor, change.ActorAccountId));
        using HttpResponseMessage history = await platform.GetAsync(path + "/access-history", Cancel);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        JsonElement decisions = (await ReadBodyAsync(history)).GetProperty("items");
        Assert.Equal(new[] { recoveryDecision, suspensionDecision },
            decisions.EnumerateArray().Select(x => x.GetProperty("decisionReference").GetGuid()));
        Assert.Equal(new[] { "Active", "Suspended" },
            decisions.EnumerateArray().Select(x => x.GetProperty("accessState").GetString()));
        await using AudDbContext aud = AudDbContext.Create(connection);
        string[] actions = await aud.AuditEnvelopes.IgnoreQueryFilters().Where(x =>
            x.ResourceId == target.OrganizationId && x.OwnerTenantId == target.TenantId && x.ActorAccountId == actor)
            .Select(x => x.ActionCode).ToArrayAsync(Cancel);
        Assert.Contains(PlatformOrganizationAccess.Suspend, actions);
        Assert.Contains(PlatformOrganizationAccess.Reactivate, actions);
    }

    [Fact]
    public async Task CreateRenameAndAppointRequireBoundFreshMfaAndAreAudited()
    {
        string connection = schema.RequireConnectionString();
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        (Guid account, Guid grant, HttpClient client) = await PlatformSignInAsync(host, connection);
        using var browser = client;
        Guid id = Guid.NewGuid();
        string path = PathOf(id);
        string name = $"Brokerage {id:N}";
        object request = new { organizationType = "Brokerage", displayName = name };
        await ExpectAsync(HttpStatusCode.PreconditionRequired, browser, HttpMethod.Post, path, request);
        await ExpectAsync(HttpStatusCode.Forbidden, browser, HttpMethod.Post, path, request, EmptyVersion, problem: "fresh_mfa_required");

        string createCode = await FreshCodeAsync(host, browser, PlatformOrganizationAccess.Create, id, EmptyVersion);
        await ExpectAsync(HttpStatusCode.Forbidden, browser, HttpMethod.Post, PathOf(Guid.NewGuid()), request, EmptyVersion,
            createCode, "fresh_mfa_required");
        using HttpResponseMessage created = await SendAsync(browser, HttpMethod.Post, path, request, EmptyVersion, createCode);
        string version = await RequireVersionAsync(created, HttpStatusCode.Created);
        var data = await ReadBodyAsync(created);
        Guid tenantId = data.GetProperty("tenantId").GetGuid();
        await ExpectAsync(HttpStatusCode.Conflict, browser, HttpMethod.Post, PathOf(Guid.NewGuid()),
            new { organizationType = "Brokerage", displayName = " " + name.ToUpperInvariant() + " " }, EmptyVersion,
            problem: "organization_exists");
        await ExpectAsync(HttpStatusCode.Conflict, browser, HttpMethod.Post, path, request, EmptyVersion, createCode, "organization_exists");

        string renamed = $"Renamed {id:N}";
        string renameCode = await FreshCodeAsync(host, browser, PlatformOrganizationAccess.Update, id, version);
        using HttpResponseMessage updated = await SendAsync(browser, HttpMethod.Put, path, new { displayName = renamed }, version, renameCode);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        string updatedVersion = updated.Headers.ETag!.ToString();
        Assert.NotEqual(version, updatedVersion);
        await ExpectAsync(HttpStatusCode.PreconditionFailed, browser, HttpMethod.Put, path, new { displayName = name }, version,
            renameCode, "stale_version");

        await ExpectAsync(HttpStatusCode.BadRequest, browser, HttpMethod.Post, path + "/initial-admin",
            new { accountId = account }, updatedVersion, problem: "invalid_request");
        var candidate = await EnrollAsync(host, connection);
        await ExpectAsync(HttpStatusCode.Conflict, browser, HttpMethod.Post, path + "/initial-admin",
            new { accountId = Guid.NewGuid() }, updatedVersion, problem: "staff_account_unavailable");
        string appointmentCode = await FreshCodeAsync(host, browser, PlatformOrganizationAccess.AssignInitialAdmin, id, updatedVersion);
        using HttpResponseMessage appointed = await SendAsync(browser, HttpMethod.Post, path + "/initial-admin",
            new { accountId = candidate.AccountId }, updatedVersion, appointmentCode);
        Assert.Equal(HttpStatusCode.OK, appointed.StatusCode);
        Guid appointment = (await ReadBodyAsync(appointed)).GetProperty("initialAdministratorGrantId").GetGuid();
        await ExpectAsync(HttpStatusCode.Conflict, browser, HttpMethod.Post, path + "/initial-admin",
            new { accountId = candidate.AccountId }, appointed.Headers.ETag!.ToString(), problem: "initial_admin_already_assigned");

        using HttpResponseMessage viewed = await browser.GetAsync(path, Cancel);
        string responseBody = await viewed.Content.ReadAsStringAsync(Cancel);
        Assert.True(viewed.StatusCode == HttpStatusCode.OK, $"Expected HTTP 200, got {(int)viewed.StatusCode}. Body: {responseBody}");
        using JsonDocument detail = JsonDocument.Parse(responseBody);
        Assert.Equal(renamed, detail.RootElement.GetProperty("displayName").GetString());
        using HttpResponseMessage list = await browser.GetAsync(PlatformOrganizationAccess.Route, Cancel);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using HttpResponseMessage tenantApi = await browser.GetAsync("/api/members", Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, tenantApi.StatusCode);

        await using OrgDbContext org = OrgDbContext.Create(connection);
        var saved = await (from roleGrant in org.MembershipRoleGrants
                           join role in org.OrganizationRoles on roleGrant.RoleId equals role.RoleId
                           join member in org.Memberships on roleGrant.MembershipId equals member.MembershipId
                           where roleGrant.RoleGrantId == appointment
                           select new { role.RoleTypeCode, member.AccountId, member.OrganizationId }).SingleAsync(Cancel);
        Assert.Equal(RoleTypes.BrokerageAdmin, saved.RoleTypeCode);
        Assert.Equal(candidate.AccountId, saved.AccountId);
        Assert.Equal(id, saved.OrganizationId);
        await using AudDbContext aud = AudDbContext.Create(connection);
        string[] actions = await aud.AuditEnvelopes.IgnoreQueryFilters().Where(x =>
            x.ResourceId == id && x.OwnerTenantId == tenantId && x.ActorAccountId == account)
            .Select(x => x.ActionCode).ToArrayAsync(Cancel);
        Assert.Contains(PlatformOrganizationAccess.Create, actions);
        Assert.Contains(PlatformOrganizationAccess.Update, actions);
        Assert.Contains(PlatformOrganizationAccess.AssignInitialAdmin, actions);
        Assert.Contains("PlatformOrganization.Read", actions);

        await using IamDbContext iam = IamDbContext.Create(connection);
        ReferenceSession session = await iam.ReferenceSessions.SingleAsync(x => x.PlatformGrantId == grant, Cancel);
        Assert.Equal("Platform", session.ContextKind);
        Assert.Null(session.MembershipId);
        Assert.Equal(TimeSpan.FromHours(4), session.AbsoluteExpiresAt - session.EstablishedAt);
        await iam.PlatformRoleGrants.Where(x => x.PlatformGrantId == grant)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.GrantState, "Revoked"), Cancel);
        using HttpResponseMessage revoked = await browser.GetAsync(path, Cancel);
        await AssertProblemAsync(revoked, HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Fact]
    public async Task InsurerAppointmentRequiresVerifiedNominationAndBrandWritesStayInTheBrokerage()
    {
        string connection = schema.RequireConnectionString();
        NominationVerifier verifier = new();
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            WithProviders = true,
            ConfigureServices = services => services.AddSingleton<IInitialInsurerAdministratorEvidence>(verifier),
        });
        (Guid actor, _, HttpClient client) = await PlatformSignInAsync(host, connection);
        using var browser = client;
        var tenants = await TwoTenants.SeedAsync(connection);
        Guid insurerId = Guid.NewGuid();
        using HttpResponseMessage insurer = await SendAsync(browser, HttpMethod.Post, PathOf(insurerId),
            new { organizationType = "InsuranceCompany", displayName = $"Insurer {insurerId:N}" },
            EmptyVersion, await FreshCodeAsync(host, browser, PlatformOrganizationAccess.Create, insurerId, EmptyVersion));
        string version = await RequireVersionAsync(insurer, HttpStatusCode.Created);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await ReadBodyAsync(insurer)).GetProperty("tenantId").ValueKind);
        var candidate = await EnrollAsync(host, connection);
        string grantPath = PathOf(insurerId) + "/initial-admin";
        Guid evidenceId = Guid.NewGuid();
        await ExpectAsync(HttpStatusCode.Conflict, browser, HttpMethod.Post, grantPath,
            new { accountId = candidate.AccountId, nominationEvidenceId = evidenceId }, version, problem: "insurer_nomination_evidence_unavailable");
        verifier.Verified = (evidenceId, insurerId, version, candidate.AccountId, actor);
        string otp = await FreshCodeAsync(host, browser, PlatformOrganizationAccess.AssignInitialAdmin, insurerId, version);
        using HttpResponseMessage appointed = await SendAsync(browser, HttpMethod.Post, grantPath,
            new { accountId = candidate.AccountId, nominationEvidenceId = evidenceId }, version, otp);
        Assert.Equal(HttpStatusCode.OK, appointed.StatusCode);
        await using OrgDbContext org = OrgDbContext.Create(connection);
        Guid grantId = (await ReadBodyAsync(appointed)).GetProperty("initialAdministratorGrantId").GetGuid();
        string role = await (from grant in org.MembershipRoleGrants
                             join definition in org.OrganizationRoles on grant.RoleId equals definition.RoleId
                             where grant.RoleGrantId == grantId
                             select definition.RoleTypeCode).SingleAsync(Cancel);
        Assert.Equal(RoleTypes.InsuranceCompanyAdmin, role);
        using HttpResponseMessage insurerMembers = await browser.GetAsync(PathOf(insurerId) + "/memberships", Cancel);
        Assert.Equal(HttpStatusCode.OK, insurerMembers.StatusCode);
        JsonElement insurerMember = Assert.Single((await ReadBodyAsync(insurerMembers)).GetProperty("items").EnumerateArray());
        Assert.Equal(candidate.AccountId, insurerMember.GetProperty("accountId").GetGuid());
        Assert.Equal(RoleTypes.InsuranceCompanyAdmin, Assert.Single(insurerMember.GetProperty("roles").EnumerateArray()).GetString());
        Guid insurerMembershipId = insurerMember.GetProperty("membershipId").GetGuid();
        using HttpResponseMessage roleHistory = await browser.GetAsync(
            PathOf(insurerId) + $"/memberships/{insurerMembershipId}/role-grants", Cancel);
        Assert.Equal(HttpStatusCode.OK, roleHistory.StatusCode);
        JsonElement initialGrant = Assert.Single((await ReadBodyAsync(roleHistory)).GetProperty("items").EnumerateArray());
        Assert.Equal(grantId, initialGrant.GetProperty("roleGrantId").GetGuid());
        Assert.Equal(actor, initialGrant.GetProperty("grantEvidence").GetProperty("actorAccountId").GetGuid());
        Assert.Equal(JsonValueKind.Null, initialGrant.GetProperty("revocationEvidence").ValueKind);

        Guid first = tenants.A.Broker.OrganizationId;
        Guid second = tenants.B.Broker.OrganizationId;
        string draft = PathOf(first) + "/brand/draft";
        object colors = new { primaryColor = "#263348", accentColor = "#A41E28" };
        await ExpectAsync(HttpStatusCode.Forbidden, browser, HttpMethod.Put, draft, colors, EmptyVersion, problem: "fresh_mfa_required");
        string code = await FreshCodeAsync(host, browser, PlatformOrganizationAccess.BrandPrefix + "SaveDraft", first, EmptyVersion);
        await ExpectAsync(HttpStatusCode.Forbidden, browser, HttpMethod.Put, PathOf(second) + "/brand/draft", colors, EmptyVersion,
            code, "fresh_mfa_required");
        using HttpResponseMessage write = await SendAsync(browser, HttpMethod.Put, draft, colors, EmptyVersion, code);
        Assert.Equal(HttpStatusCode.OK, write.StatusCode);
        Assert.NotEqual(EmptyVersion, write.Headers.ETag!.ToString());
        using HttpResponseMessage untouched = await browser.GetAsync(PathOf(second) + "/brand", Cancel);
        Assert.Equal(EmptyVersion, untouched.Headers.ETag!.ToString());
        using HttpResponseMessage noBrand = await browser.GetAsync(PathOf(insurerId) + "/brand", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, noBrand.StatusCode);

        string insurerVersion = appointed.Headers.ETag!.Tag;
        // Platform and insurer administrators use independent client addresses and real OTP limits.
        using HttpClient insurerStaff = await host.SignedInAsync(candidate.AccountId,
            await org.Memberships.Where(x => x.OrganizationId == insurerId).Select(x => x.MembershipId).SingleAsync(Cancel),
            insurerId, sourceAddress: IPAddress.Parse("127.0.0.2"));
        const string membersPath = "/api/insurer/members";
        using HttpResponseMessage beforeGrant = await insurerStaff.GetAsync(membersPath, Cancel);
        await AssertProblemAsync(beforeGrant, HttpStatusCode.Forbidden, "permission_denied");
        foreach (var operation in new[] { "Member.Read", "Member.Manage", "Role.Assign" })
        {
            Guid delegationId = Guid.NewGuid();
            using HttpResponseMessage proof = await browser.PostAsJsonAsync("/api/auth/fresh-action", new
            {
                operation = DelegationActions.PlatformGrant, organizationId = insurerId, delegationId,
                version = EmptyVersion, captchaResponse = ApiTestHost.SyntheticCaptcha,
            }, Cancel);
            Assert.Equal(HttpStatusCode.Accepted, proof.StatusCode);
            using HttpResponseMessage granted = await SendAsync(browser, HttpMethod.Post, PathOf(insurerId) + $"/delegations/{delegationId}",
                new { operation, membershipId = insurerMembershipId, mayDelegate = false, expiresAt = host.Clock.GetUtcNow().AddHours(1) },
                EmptyVersion, host.Codes.Latest);
            Assert.Equal(HttpStatusCode.Created, granted.StatusCode);
        }
        using HttpResponseMessage localMembers = await insurerStaff.GetAsync(membersPath, Cancel);
        localMembers.EnsureSuccessStatusCode();
        Assert.Equal(insurerMembershipId, Assert.Single((await ReadBodyAsync(localMembers)).GetProperty("items").EnumerateArray())
            .GetProperty("membershipId").GetGuid());
        using HttpResponseMessage foreignMember = await insurerStaff.GetAsync($"{membersPath}/{tenants.A.Broker.MembershipId}", Cancel);
        await AssertProblemAsync(foreignMember, HttpStatusCode.NotFound, "member_not_found");
        using HttpClient ordinaryAdmin = await host.SignedInAsync(candidate.AccountId, insurerMembershipId, insurerId, AuthLevels.Password);
        using HttpResponseMessage requiresMfa = await ordinaryAdmin.GetAsync(membersPath, Cancel);
        await AssertProblemAsync(requiresMfa, HttpStatusCode.Forbidden, "mfa_required");

        var newStaff = await EnrollAsync(host, connection);
        var addMember = new { loginIdentifier = newStaff.Login, roles = new[] { RoleTypes.InsuranceClaimsOperator } };
        const string memberKey = "synthetic-insurer-member";
        try
        {
            await VerifyInsurerMemberLifecycleAsync();
        }
        finally
        {
            await using var ledger = OperationsDbContext.Create(connection);
            await ledger.TechnicalReceipts.IgnoreQueryFilters().Where(x => x.OwnerTenantId == null
                && x.ActorAccountId == candidate.AccountId && x.ActingOrganizationId == insurerId
                && x.IdempotencyKey == memberKey).ExecuteDeleteAsync(CancellationToken.None);
        }

        async Task VerifyInsurerMemberLifecycleAsync()
        {
            using HttpResponseMessage added = await insurerStaff.PostWithKeyAsync(membersPath, addMember, memberKey);
            string memberVersion = await RequireVersionAsync(added, HttpStatusCode.Created);
            var member = await ReadBodyAsync(added);
            Guid membershipId = member.GetProperty("membershipId").GetGuid();
            string memberPath = $"{membersPath}/{membershipId}";
            Assert.Equal(memberPath, added.Headers.Location!.OriginalString);
            using HttpResponseMessage replay = await insurerStaff.PostWithKeyAsync(membersPath, addMember, memberKey);
            Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
            Assert.Equal(membershipId, (await ReadBodyAsync(replay)).GetProperty("membershipId").GetGuid());
            using HttpClient operatorSession = await host.SignedInAsync(newStaff.AccountId, membershipId, insurerId);
            using HttpClient secondOperatorSession = await host.SignedInAsync(newStaff.AccountId, membershipId, insurerId);
            using HttpResponseMessage noOperationalPermission = await operatorSession.GetAsync("/api/insurer/reports/referrals", Cancel);
            await AssertProblemAsync(noOperationalPermission, HttpStatusCode.Forbidden, "permission_denied");
            await ExpectAsync(HttpStatusCode.Forbidden, insurerStaff, HttpMethod.Put, memberPath + "/roles",
                new { roles = Array.Empty<string>() }, memberVersion, problem: "fresh_mfa_required");

            async Task<string> MemberCodeAsync(string operation, string memberTag)
            {
                using HttpResponseMessage requested = await insurerStaff.PostAsJsonAsync("/api/auth/fresh-action",
                    new { operation, membershipId, version = memberTag, captchaResponse = ApiTestHost.SyntheticCaptcha }, Cancel);
                Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
                return host.Codes.Latest;
            }
            using HttpResponseMessage removedRole = await SendAsync(insurerStaff, HttpMethod.Put, memberPath + "/roles",
                new { roles = Array.Empty<string>() }, memberVersion, await MemberCodeAsync("InsurerMember.ChangeRoles", memberVersion));
            string nextMemberVersion = await RequireVersionAsync(removedRole, HttpStatusCode.OK);
            Assert.Empty((await ReadBodyAsync(removedRole)).GetProperty("roles").EnumerateArray());
            using HttpResponseMessage sessionAfterRoleRemoval = await operatorSession.GetAsync("/api/auth/session", Cancel);
            Assert.Equal(HttpStatusCode.OK, sessionAfterRoleRemoval.StatusCode);

            // The insurer's administrator creates accounts under the same rules, for its own role only.
            object NewAccount(string role) => new
            {
                loginIdentifier = $"insurer-staff-{Guid.NewGuid():N}@example.invalid",
                mobile = $"0900{Random.Shared.Next(1_000_000, 9_999_999)}", roles = new[] { role },
            };
            using HttpResponseMessage brokerRole = await insurerStaff.PostWithKeyAsync(
                membersPath + "/accounts", NewAccount(RoleTypes.Broker), memberKey);
            await AssertProblemAsync(brokerRole, HttpStatusCode.BadRequest, "invalid_request");
            using HttpResponseMessage account = await insurerStaff.PostWithKeyAsync(
                membersPath + "/accounts", NewAccount(RoleTypes.InsuranceClaimsOperator), memberKey);
            Assert.Equal(HttpStatusCode.Created, account.StatusCode);
            Assert.False(string.IsNullOrEmpty((await ReadBodyAsync(account)).GetProperty("temporaryPassword").GetString()));
            using HttpResponseMessage reset = await SendAsync(insurerStaff, HttpMethod.Post, memberPath + "/password-reset",
                new { }, nextMemberVersion, await MemberCodeAsync("Member.ResetPassword", nextMemberVersion));
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
            using HttpResponseMessage endedByReset = await operatorSession.GetAsync("/api/auth/session", Cancel);
            await AssertProblemAsync(endedByReset, HttpStatusCode.Unauthorized, "authentication_required");
            using HttpClient thirdOperatorSession = await host.SignedInAsync(newStaff.AccountId, membershipId, insurerId);
            using HttpClient fourthOperatorSession = await host.SignedInAsync(newStaff.AccountId, membershipId, insurerId);
            await ExpectAsync(HttpStatusCode.PreconditionFailed, insurerStaff, HttpMethod.Post, memberPath + "/deactivate",
                new { }, memberVersion);
            await using var iam = IamDbContext.Create(connection);
            var operatorSessions = iam.ReferenceSessions.AsNoTracking().Where(x =>
                x.RevocationReasonCode != "PasswordReset" && x.AccountId == newStaff.AccountId && x.MembershipId == membershipId && x.ActingOrganizationId == insurerId);
            var before = await operatorSessions.ToListAsync(Cancel);
            Assert.Equal(2, before.Count);
            Assert.All(before, x => Assert.Equal("Active", x.SessionState));

            using HttpResponseMessage deactivated = await SendAsync(insurerStaff, HttpMethod.Post, memberPath + "/deactivate",
                new { }, nextMemberVersion, await MemberCodeAsync("InsurerMember.Deactivate", nextMemberVersion));
            string inactiveVersion = await RequireVersionAsync(deactivated, HttpStatusCode.OK);
            Assert.Equal("Inactive", (await ReadBodyAsync(deactivated)).GetProperty("state").GetString());
            var after = await operatorSessions.ToListAsync(Cancel);
            Assert.Equal(2, after.Count);
            Assert.All(after, x =>
            {
                Assert.Equal("Revoked", x.SessionState);
                Assert.NotNull(x.RevokedAt);
                Assert.Equal("MembershipChanged", x.RevocationReasonCode);
            });
            using HttpResponseMessage inactiveSession = await thirdOperatorSession.GetAsync("/api/auth/session", Cancel);
            await AssertProblemAsync(inactiveSession, HttpStatusCode.Unauthorized, "authentication_required");
            await ExpectAsync(HttpStatusCode.Unauthorized, fourthOperatorSession, HttpMethod.Post, memberPath + "/deactivate",
                new { }, inactiveVersion, problem: "authentication_required");
            using HttpResponseMessage persisted = await insurerStaff.GetAsync(memberPath, Cancel);
            Assert.Equal(inactiveVersion, await RequireVersionAsync(persisted, HttpStatusCode.OK));
            await using AudDbContext memberAudit = AudDbContext.Create(connection);
            Assert.Single(await memberAudit.AuditEnvelopes.IgnoreQueryFilters().Where(x => x.ActionCode == "Member.Add"
                && x.ResourceId == membershipId && x.ActingOrganizationId == insurerId && x.OwnerTenantId == null).ToListAsync(Cancel));
            Assert.Single(await memberAudit.AuditEnvelopes.IgnoreQueryFilters().Where(x => x.ActionCode == "Member.Deactivate"
                && x.ResourceId == membershipId && x.ActingOrganizationId == insurerId && x.OwnerTenantId == null
                && x.EvidenceClass == "A").ToListAsync(Cancel));
        }

        string suspendOtp = await FreshCodeAsync(host, browser, PlatformOrganizationAccess.Suspend, insurerId, insurerVersion);
        using HttpResponseMessage suspended = await SendAsync(browser, HttpMethod.Post, PathOf(insurerId) + "/suspend",
            new { suspensionKind = "Security", decisionReference = Guid.NewGuid() }, insurerVersion, suspendOtp);
        Assert.Equal(HttpStatusCode.OK, suspended.StatusCode);
        using HttpResponseMessage history = await browser.GetAsync(PathOf(insurerId) + "/access-history", Cancel);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        JsonElement decision = Assert.Single((await ReadBodyAsync(history)).GetProperty("items").EnumerateArray());
        Assert.Equal("Suspended", decision.GetProperty("accessState").GetString());
        await using AudDbContext audit = AudDbContext.Create(connection);
        AuditEnvelope observation = await audit.AuditEnvelopes.IgnoreQueryFilters().SingleAsync(x =>
            x.ActionCode == "PlatformOrganization.ReadAccessHistory" && x.ResourceId == insurerId, Cancel);
        Assert.Null(observation.OwnerTenantId);
        using HttpResponseMessage expiredAuthority = await insurerStaff.GetAsync("/api/auth/session", Cancel);
        await AssertProblemAsync(expiredAuthority, HttpStatusCode.Unauthorized, "authentication_required");
    }

    internal static async Task<(Guid AccountId, Guid GrantId, HttpClient Client)> PlatformSignInAsync(ApiTestHost host, string connection)
    {
        var staff = await EnrollAsync(host, connection);
        Guid grantId = Guid.NewGuid();
        await using (IamDbContext database = IamDbContext.Create(connection))
        {
            database.PlatformRoleGrants.Add(new PlatformRoleGrant
            {
                PlatformGrantId = grantId, AccountId = staff.AccountId, AuthorityDecisionId = Guid.NewGuid(),
                OwnerApprovalEvidenceId = Guid.NewGuid(), IdentityEvidenceId = Guid.NewGuid(), RoleCode = "PlatformSuperAdmin",
                GrantState = "Active", EffectiveFrom = host.Clock.GetUtcNow(),
            });
            await database.SaveChangesAsync(Cancel);
        }

        HttpClient browser = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(browser);
        using HttpResponseMessage challenge = await browser.PostAsJsonAsync("/api/auth/staff/sign-in", new
        {
            loginIdentifier = staff.Login, password = staff.Password, captchaResponse = ApiTestHost.SyntheticCaptcha, platform = true,
        }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, challenge.StatusCode);
        using HttpResponseMessage otp = await browser.PostAsJsonAsync("/api/auth/staff/otp", new { code = host.Codes.Latest }, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, otp.StatusCode);
        await ApiTestHost.AddCsrfTokenAsync(browser);
        return (staff.AccountId, grantId, browser);
    }

    internal static async Task<(Guid AccountId, string Login, string Password)> EnrollAsync(ApiTestHost host, string connection)
    {
        await using var scope = host.Services.CreateAsyncScope();
        IStaffEnrollment service = scope.ServiceProvider.GetRequiredService<IStaffEnrollment>();
        string login = $"platform-test-{Guid.NewGuid():N}@example.invalid";
        string password = $"Synthetic-{Guid.NewGuid():N}";
        string phone = $"+98900{Random.Shared.Next(1000000, 9999999)}";
        var enrollment = await service.SendPhoneCodeAsync(login, password, phone, Cancel);
        Assert.True(enrollment.ConfirmPhone(host.Codes.Latest));
        await using IamDbContext database = IamDbContext.Create(connection);
        await using var transaction = await database.Database.BeginTransactionAsync(Cancel);
        await service.CreateAccountAsync(transaction.GetDbTransaction(), enrollment, Cancel);
        await transaction.CommitAsync(Cancel);
        return (enrollment.AccountId, login, password);
    }

    private static async Task<string> FreshCodeAsync(ApiTestHost host, HttpClient browser, string operation, Guid id, string version)
    {
        using HttpResponseMessage response = await browser.PostAsJsonAsync("/api/auth/fresh-action",
            new { operation, organizationId = id, version, captchaResponse = ApiTestHost.SyntheticCaptcha }, Cancel);
        if (response.StatusCode != HttpStatusCode.Accepted)
        {
            string? problemCode = response.Content.Headers.ContentType?.MediaType == "application/problem+json"
                ? (await ReadBodyAsync(response)).GetProperty("code").GetString()
                : null;
            Assert.Fail($"Expected 202 for {operation}, got {(int)response.StatusCode} ({problemCode ?? "no problem code"}). "
                + $"Retry-After: {response.Headers.RetryAfter?.ToString() ?? "absent"}.");
        }
        return host.Codes.Latest;
    }

    private static async Task ExpectAsync(HttpStatusCode status, HttpClient browser, HttpMethod method, string path, object body,
        string? version = null, string? code = null, string? problem = null)
    {
        using HttpResponseMessage response = await SendAsync(browser, method, path, body, version, code);
        if (problem is null)
        {
            Assert.Equal(status, response.StatusCode);
        }
        else
        {
            await AssertProblemAsync(response, status, problem);
        }
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient browser, HttpMethod method, string path, object body,
        string? version, string? code = null)
    {
        using HttpRequestMessage request = new(method, path) { Content = JsonContent.Create(body) };
        if (version is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", version);
        }
        if (code is not null)
        {
            request.Headers.TryAddWithoutValidation(FreshActionMfa.CodeHeader, code);
        }
        return await browser.SendAsync(request, Cancel);
    }

    private static async Task<string> RequireVersionAsync(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        if (response.StatusCode != expectedStatus)
        {
            string problem = await response.Content.ReadAsStringAsync(Cancel);
            Assert.Fail($"Expected HTTP {(int)expectedStatus}, got {(int)response.StatusCode}. Body: {problem}");
        }

        var version = response.Headers.ETag;
        Assert.True(version is { IsWeak: false }, $"HTTP {(int)expectedStatus} must include a strong ETag.");
        return version.Tag;
    }

    private static string PathOf(Guid id) => $"{PlatformOrganizationAccess.Route}/{id}";

    private sealed class NominationVerifier : IInitialInsurerAdministratorEvidence
    {
        internal (Guid EvidenceId, Guid OrganizationId, string Version, Guid Candidate, Guid Actor)? Verified { get; set; }

        public Task<bool> IsVerifiedAsync(Guid evidenceId, Guid organizationId, string organizationVersion, Guid candidateAccountId,
            Guid appointingAccountId, DbTransaction transaction, CancellationToken cancellationToken) =>
            Task.FromResult(Verified == (evidenceId, organizationId, organizationVersion, candidateAccountId, appointingAccountId));
    }

    private sealed class ReactivationVerifier : IOrganizationReactivationEvidence
    {
        internal (Guid Decision, Guid Organization, string Version, string Kind, Guid Actor)? Verified { get; set; }

        public Task<bool> IsVerifiedAsync(Guid decisionReference, Guid organizationId, string organizationVersion,
            string suspensionKind, Guid actorAccountId, DbTransaction transaction, CancellationToken token) =>
            Task.FromResult(Verified == (decisionReference, organizationId, organizationVersion, suspensionKind, actorAccountId));
    }
}
