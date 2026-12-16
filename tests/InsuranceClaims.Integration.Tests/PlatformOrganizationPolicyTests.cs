using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Api;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

public sealed class PlatformOrganizationPolicyTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public void StaffAccountDirectoryProjectsOnlyAccountMetadataWithAStaffCredential()
    {
        using IamDbContext database = IamDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        var directory = StaffAccountDirectory.StaffAccountSummaries(database);
        string page = directory.OrderBy(x => x.AccountId).Skip(50).Take(51).ToQueryString();
        Guid accountId = Guid.NewGuid();
        string detail = directory.Where(x => x.AccountId == accountId).ToQueryString();

        Assert.Contains("[Iam_StaffCredential]", page, StringComparison.Ordinal);
        Assert.Contains("EXISTS", page, StringComparison.Ordinal);
        Assert.Contains("[AccountStatus]", page, StringComparison.Ordinal);
        Assert.Matches(@"ORDER BY \[\w+\]\.\[AccountId\]", page);
        Assert.Contains("FETCH NEXT", page, StringComparison.Ordinal);
        Assert.DoesNotContain("PasswordVerifier", page, StringComparison.Ordinal);
        Assert.DoesNotContain("SecurityGeneration", page, StringComparison.Ordinal);
        Assert.Matches(@"\[\w+\]\.\[AccountId\] =", detail);
    }

    [Fact]
    public void AccountMembershipDirectoryScopesTheAccountAndPagesItsOrganizationRecords()
    {
        using OrgDbContext database = OrgDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        string sql = PlatformOrganizationEndpoints.AccountMembershipPage(database, Guid.NewGuid(), 2).ToQueryString();

        Assert.Contains("[Org_Membership]", sql, StringComparison.Ordinal);
        Assert.Contains("[Org_Organization]", sql, StringComparison.Ordinal);
        Assert.Matches(@"WHERE \[\w+\]\.\[AccountId\] =", sql);
        Assert.Matches(@"ORDER BY \[\w+\]\.\[EffectiveFrom\], \[\w+\]\.\[MembershipId\]", sql);
        Assert.Contains("FETCH NEXT", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AccountDirectoriesRequirePlatformMfaAndValidateInputBeforeLookup()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            AllowTestSignIn = true,
            ConfigureServices = services => services.AddScoped(_ => new OrgDbContext(new DbContextOptions<OrgDbContext>())),
        });
        const string root = "/api/platform/accounts";
        string detail = $"{root}/{Guid.NewGuid()}/memberships";
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        using HttpClient password = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid(), platformAuthLevel: AuthLevels.Password);
        using HttpClient platform = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid());

        foreach (string path in new[] { root, detail })
        {
            using HttpResponseMessage challenge = await anonymous.GetAsync(path, Cancel);
            await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
            using HttpResponseMessage denied = await member.GetAsync(path, Cancel);
            await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
            using HttpResponseMessage missingMfa = await password.GetAsync(path, Cancel);
            await AssertProblemAsync(missingMfa, HttpStatusCode.Forbidden, "access_denied");
            foreach (string page in new[] { "0", "-1", "42949673", "invalid" })
            {
                using HttpResponseMessage invalid = await platform.GetAsync(path + "?page=" + page, Cancel);
                await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "invalid_request");
            }
        }

        using HttpResponseMessage invalidAccount = await platform.GetAsync($"{root}/invalid/memberships", Cancel);
        await AssertProblemAsync(invalidAccount, HttpStatusCode.NotFound, "resource_unavailable");
    }

    [Fact]
    public void RolePermissionCatalogScopesTheRoleAndPolicyVersionInSqlServer()
    {
        using OrgDbContext database = OrgDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        string sql = PlatformOrganizationEndpoints.RolePermissionPage(database, Guid.NewGuid(), Guid.NewGuid(), 2, 2)
            .ToQueryString();

        Assert.Contains("[Org_RolePermission]", sql, StringComparison.Ordinal);
        Assert.Contains("[Org_Permission]", sql, StringComparison.Ordinal);
        Assert.Matches(@"WHERE \[\w+\]\.\[OrganizationId\] = \S+ AND \[\w+\]\.\[RoleId\] = \S+ AND \[\w+\]\.\[RoleVersion\] =", sql);
        Assert.Matches(@"ORDER BY \[\w+\]\.\[OperationCode\], \[\w+\]\.\[PermittedResourceKind\], \[\w+\]\.\[PermissionPolicyVersion\], \[\w+\]\.\[PermissionId\]", sql);
        Assert.Contains("OFFSET", sql, StringComparison.Ordinal);
        Assert.Contains("FETCH NEXT", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RolePermissionCatalogChecksPlatformMfaAndInputBeforeLookup()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            AllowTestSignIn = true,
            ConfigureServices = services => services.AddScoped(_ => new OrgDbContext(new DbContextOptions<OrgDbContext>())),
        });
        Guid organization = Guid.NewGuid();
        Guid role = Guid.NewGuid();
        string root = PlatformOrganizationAccess.Route;
        string path = $"{root}/{organization}/roles/{role}/permissions";
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        using HttpClient password = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid(), platformAuthLevel: AuthLevels.Password);
        using HttpClient platform = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid());

        using HttpResponseMessage challenge = await anonymous.GetAsync(path, Cancel);
        await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage denied = await member.GetAsync(path, Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        using HttpResponseMessage missingMfa = await password.GetAsync(path, Cancel);
        await AssertProblemAsync(missingMfa, HttpStatusCode.Forbidden, "access_denied");

        foreach (string page in new[] { "0", "-1", "42949673", "invalid" })
        {
            using HttpResponseMessage invalid = await platform.GetAsync(path + "?page=" + page, Cancel);
            await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "invalid_request");
        }
        using HttpResponseMessage invalidOrganization = await platform.GetAsync($"{root}/invalid/roles/{role}/permissions", Cancel);
        await AssertProblemAsync(invalidOrganization, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage invalidRole = await platform.GetAsync($"{root}/{organization}/roles/{Guid.Empty}/permissions", Cancel);
        await AssertProblemAsync(invalidRole, HttpStatusCode.NotFound, "resource_unavailable");
    }

    [Fact]
    public void RoleGrantHistoryScopesBothIdentifiersAndPagesStoredGrantsInSqlServer()
    {
        using OrgDbContext database = OrgDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        string sql = PlatformOrganizationEndpoints.MembershipRoleGrantPage(database, Guid.NewGuid(), Guid.NewGuid(), 2)
            .ToQueryString();

        Assert.Contains("[Org_MembershipRoleGrant]", sql, StringComparison.Ordinal);
        Assert.Matches(@"WHERE \[\w+\]\.\[OrganizationId\] = \S+ AND \[\w+\]\.\[MembershipId\] =", sql);
        Assert.Matches(@"ORDER BY \[\w+\]\.\[EffectiveFrom\] DESC, \[\w+\]\.\[RoleGrantId\] DESC", sql);
        Assert.Contains("OFFSET", sql, StringComparison.Ordinal);
        Assert.Contains("FETCH NEXT", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RoleGrantHistoryChecksPlatformMfaAndInputBeforeLookingUpMembership()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            AllowTestSignIn = true,
            ConfigureServices = services => services.AddScoped(_ => new OrgDbContext(new DbContextOptions<OrgDbContext>())),
        });
        Guid organization = Guid.NewGuid();
        Guid membership = Guid.NewGuid();
        string root = PlatformOrganizationAccess.Route;
        string path = $"{root}/{organization}/memberships/{membership}/role-grants";
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), membership);
        using HttpClient password = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid(), platformAuthLevel: AuthLevels.Password);
        using HttpClient platform = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid());

        using HttpResponseMessage challenge = await anonymous.GetAsync(path, Cancel);
        await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage denied = await member.GetAsync(path, Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        using HttpResponseMessage missingMfa = await password.GetAsync(path, Cancel);
        await AssertProblemAsync(missingMfa, HttpStatusCode.Forbidden, "access_denied");

        foreach (string page in new[] { "0", "-1", "42949673", "invalid" })
        {
            using HttpResponseMessage invalid = await platform.GetAsync(path + "?page=" + page, Cancel);
            await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "invalid_request");
        }

        using HttpResponseMessage invalidOrganization = await platform.GetAsync(
            $"{root}/invalid/memberships/{membership}/role-grants", Cancel);
        await AssertProblemAsync(invalidOrganization, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage invalidMembership = await platform.GetAsync(
            $"{root}/{organization}/memberships/{Guid.Empty}/role-grants", Cancel);
        await AssertProblemAsync(invalidMembership, HttpStatusCode.NotFound, "resource_unavailable");
    }

    [Fact]
    public void MembershipDirectoryScopesAndPagesOneOrganizationInSqlServer()
    {
        using OrgDbContext database = OrgDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        string sql = PlatformOrganizationEndpoints.MembershipDirectoryPage(database, Guid.NewGuid(), 2).ToQueryString();

        Assert.Contains("[Org_Membership]", sql, StringComparison.Ordinal);
        Assert.Matches(@"WHERE \[\w+\]\.\[OrganizationId\] =", sql);
        Assert.Matches(@"ORDER BY \[\w+\]\.\[EffectiveFrom\], \[\w+\]\.\[MembershipId\]", sql);
        Assert.Contains("OFFSET", sql, StringComparison.Ordinal);
        Assert.Contains("FETCH NEXT", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MembershipDirectoryRequiresPlatformAuthorityAndValidatesInputBeforeLookup()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            AllowTestSignIn = true,
            ConfigureServices = services => services.AddScoped(_ => new OrgDbContext(new DbContextOptions<OrgDbContext>())),
        });
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        using HttpClient platform = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid());
        string path = $"{PlatformOrganizationAccess.Route}/{Guid.NewGuid()}/memberships";
        using HttpResponseMessage challenge = await anonymous.GetAsync(path, Cancel);
        await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage denied = await member.GetAsync(path + "?page=0", Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");

        foreach (string page in new[] { "0", "-1", "42949673", "invalid" })
        {
            using HttpResponseMessage invalidPage = await platform.GetAsync(path + "?page=" + page, Cancel);
            await AssertProblemAsync(invalidPage, HttpStatusCode.BadRequest, "invalid_request");
        }
        foreach (string id in new[] { "invalid", Guid.Empty.ToString() })
        {
            using HttpResponseMessage invalidId = await platform.GetAsync(
                $"{PlatformOrganizationAccess.Route}/{id}/memberships", Cancel);
            await AssertProblemAsync(invalidId, HttpStatusCode.NotFound, "resource_unavailable");
        }
    }

    [Fact]
    public void RelationshipDirectoryOrdersAndPagesTheRecordedRelationshipsInSqlServer()
    {
        using OrgDbContext database = OrgDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        string sql = PlatformOrganizationEndpoints.RelationshipDirectoryPage(database, 2).ToQueryString();

        Assert.Contains("[Org_OrganizationRelationship]", sql, StringComparison.Ordinal);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(sql, @"INNER JOIN \[dbo\]\.\[Org_Organization\]").Count);
        Assert.Matches(@"ORDER BY \[\w+\]\.\[DisplayName\], \[\w+\]\.\[DisplayName\], \[\w+\]\.\[OrganizationRelationshipId\]", sql);
        Assert.Contains("OFFSET", sql, StringComparison.Ordinal);
        Assert.Contains("FETCH NEXT", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("WHERE", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RelationshipDirectoryRequiresPlatformAuthorityAndValidatesPageBeforeLookup()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            AllowTestSignIn = true,
            ConfigureServices = services => services.AddScoped(_ => new OrgDbContext(new DbContextOptions<OrgDbContext>())),
        });
        const string path = "/api/platform/organization-relationships";
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        using HttpClient platform = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid());
        using HttpResponseMessage challenge = await anonymous.GetAsync(path, Cancel);
        await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage denied = await member.GetAsync(path + "?page=0", Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        foreach (string value in new[] { "0", "-1", "42949673", "invalid" })
        {
            using HttpResponseMessage invalid = await platform.GetAsync(path + "?page=" + value, Cancel);
            await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "invalid_request");
        }
    }

    [Fact]
    public void RelationshipHistoryScopesAndOrdersRecordedDecisionsInSqlServer()
    {
        using OrgDbContext database = OrgDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        string sql = PlatformOrganizationEndpoints.RelationshipHistoryPage(database, Guid.NewGuid(), 2, 1).ToQueryString();

        Assert.Contains("[Org_RelationshipApproval]", sql, StringComparison.Ordinal);
        Assert.Matches(@"WHERE \[\w+\]\.\[RelationshipId\] =", sql);
        Assert.Matches(@"ORDER BY \[\w+\]\.\[DecidedAt\] DESC, \[\w+\]\.\[RelationshipApprovalId\] DESC", sql);
        Assert.Contains("OFFSET", sql, StringComparison.Ordinal);
        Assert.Contains("FETCH NEXT", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RelationshipHistoryRequiresPlatformAuthorityAndValidatesInputBeforeLookup()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            AllowTestSignIn = true,
            ConfigureServices = services => services.AddScoped(_ => new OrgDbContext(new DbContextOptions<OrgDbContext>())),
        });
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        using HttpClient platform = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid());
        const string root = "/api/platform/organization-relationships";
        string path = $"{root}/{Guid.NewGuid()}/history";
        using HttpResponseMessage challenge = await anonymous.GetAsync(path, Cancel);
        await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage denied = await member.GetAsync(path + "?page=0", Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");

        foreach (string query in new[] { "page=0", "page=-1", "page=42949673", "page=invalid", "pageSize=0", "pageSize=51" })
        {
            using HttpResponseMessage invalidPage = await platform.GetAsync(path + "?" + query, Cancel);
            await AssertProblemAsync(invalidPage, HttpStatusCode.BadRequest, "invalid_request");
        }

        using HttpResponseMessage invalidId = await platform.GetAsync($"{root}/invalid/history", Cancel);
        await AssertProblemAsync(invalidId, HttpStatusCode.NotFound, "resource_unavailable");
    }

    [Fact]
    public void OrganizationResponseJsonContractKeepsTheRowVersionInTheHeader()
    {
        var contract = JsonSerializerOptions.Web.GetTypeInfo(typeof(PlatformOrganizationDetail));

        Assert.Contains(contract.Properties, property => property.Name == "organizationId" && property.Get is not null);
        Assert.DoesNotContain(contract.Properties, property => property.Name == "rowVersion");
    }

    [Fact]
    public void OrganizationDetailFilterAndListOrderingTranslateToSqlServer()
    {
        using OrgDbContext database = OrgDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        var organizations = PlatformOrganizationEndpoints.Details(database);
        Guid organizationId = Guid.NewGuid();

        string details = organizations.Where(x => x.OrganizationId == organizationId).ToQueryString();
        string list = organizations.OrderBy(x => x.DisplayName).ThenBy(x => x.OrganizationId)
            .Skip(50).Take(51).ToQueryString();

        Assert.Contains("LEFT JOIN", details, StringComparison.Ordinal);
        Assert.Contains("WHERE", details, StringComparison.Ordinal);
        Assert.Contains("ORDER BY", list, StringComparison.Ordinal);
        Assert.Contains("FETCH NEXT", list, StringComparison.Ordinal);
    }

    [Fact]
    public void AccessHistoryScopesAndPagesDecisionsInSqlServer()
    {
        using OrgDbContext database = OrgDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        string sql = PlatformOrganizationEndpoints.AccessHistoryPage(database, Guid.NewGuid(), 2).ToQueryString();

        Assert.Contains("[Org_OrganizationAccessChange]", sql, StringComparison.Ordinal);
        Assert.Matches(@"WHERE \[\w+\]\.\[OrganizationId\] =", sql);
        Assert.Matches(@"ORDER BY \[\w+\]\.\[OccurredAt\] DESC, \[\w+\]\.\[ChangeId\] DESC", sql);
        Assert.Contains("OFFSET", sql, StringComparison.Ordinal);
        Assert.Contains("FETCH NEXT", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AccessHistoryDeniesAnonymousAndOrganizationSessionsBeforeLookup()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        string target = $"{PlatformOrganizationAccess.Route}/{Guid.NewGuid()}/access-history";

        using HttpResponseMessage challenge = await anonymous.GetAsync(target, Cancel);
        await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage denied = await member.GetAsync(target, Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        using HttpResponseMessage malformed = await member.GetAsync($"{PlatformOrganizationAccess.Route}/invalid/access-history?page=0", Cancel);
        await AssertProblemAsync(malformed, HttpStatusCode.Forbidden, "access_denied");
    }

    [Fact]
    public async Task AccessHistoryRejectsInvalidInputBeforeLookup()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            AllowTestSignIn = true,
            ConfigureServices = services => services.AddScoped(_ => new OrgDbContext(new DbContextOptions<OrgDbContext>())),
        });
        using HttpClient platform = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid());
        foreach (string id in new[] { "invalid", Guid.Empty.ToString() })
        {
            using HttpResponseMessage invalidId = await platform.GetAsync(
                $"{PlatformOrganizationAccess.Route}/{id}/access-history", Cancel);
            await AssertProblemAsync(invalidId, HttpStatusCode.NotFound, "resource_unavailable");
        }

        string path = $"{PlatformOrganizationAccess.Route}/{Guid.NewGuid()}/access-history";
        foreach (string page in new[] { "0", "-1", "42949673", "2147483648", "invalid" })
        {
            using HttpResponseMessage invalidPage = await platform.GetAsync(path + "?page=" + page, Cancel);
            await AssertProblemAsync(invalidPage, HttpStatusCode.BadRequest, "invalid_request");
        }
    }

    [Fact]
    public async Task AnOrganizationSessionCannotReadOrCreatePlatformOrganizations()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        string target = $"{PlatformOrganizationAccess.Route}/{Guid.NewGuid()}";

        using HttpResponseMessage challenge = await anonymous.GetAsync(target, Cancel);
        await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage denied = await member.GetAsync(target + "/brand", Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        using HttpResponseMessage create = await member.PostAsJsonAsync(target,
            new { organizationType = "Brokerage", displayName = "Synthetic" }, Cancel);
        await AssertProblemAsync(create, HttpStatusCode.Forbidden, "access_denied");
    }

    [Theory]
    [InlineData("suspend", PlatformOrganizationAccess.Suspend)]
    [InlineData("reactivate", PlatformOrganizationAccess.Reactivate)]
    public async Task LifecycleWritesRequireAPlatformSession(string action, string operation)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        string path = $"{PlatformOrganizationAccess.Route}/{Guid.NewGuid()}/{action}";

        using HttpResponseMessage challenge = await anonymous.PostAsJsonAsync(path, new { decisionReference = Guid.NewGuid() }, Cancel);
        await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage denied = await member.PostAsJsonAsync(path, new { decisionReference = Guid.NewGuid() }, Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        Assert.Equal("organizationId", FreshActionMfa.ResourceParameter(operation));
        Assert.False(FreshActionMfa.IsVersionTag("\"0\"", operation));
    }

    [Fact]
    public async Task SubscriptionReadsAndWritesRequireAPlatformSession()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        string path = $"{PlatformOrganizationAccess.Route}/{Guid.NewGuid()}/subscription";

        using HttpResponseMessage anonymousRead = await anonymous.GetAsync(path, Cancel);
        await AssertProblemAsync(anonymousRead, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage anonymousWrite = await anonymous.PostAsJsonAsync(path, new { }, Cancel);
        await AssertProblemAsync(anonymousWrite, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage memberRead = await member.GetAsync(path, Cancel);
        await AssertProblemAsync(memberRead, HttpStatusCode.Forbidden, "access_denied");
        using HttpResponseMessage memberWrite = await member.PostAsJsonAsync(path, new { }, Cancel);
        await AssertProblemAsync(memberWrite, HttpStatusCode.Forbidden, "access_denied");
        Assert.Equal("organizationId", FreshActionMfa.ResourceParameter(PlatformOrganizationAccess.RecordSubscription));
    }

    [Theory]
    [InlineData(AuthLevels.Mfa, true, false, false, true)]
    [InlineData(AuthLevels.Password, true, false, false, false)]
    [InlineData(AuthLevels.Otp, true, false, false, false)]
    [InlineData(AuthLevels.Mfa, false, false, false, false)]
    [InlineData(AuthLevels.Mfa, true, true, false, false)]
    [InlineData(AuthLevels.Mfa, true, false, true, false)]
    public void PlatformAuthorityRequiresItsOwnMfaContext(string authLevel, bool grant, bool membership,
        bool tenantHost, bool expected)
    {
        DefaultHttpContext http = new();
        if (tenantHost)
        {
            http.Features.Set(new TenantRequestContext(Guid.NewGuid(), Guid.NewGuid(), "Synthetic"));
        }

        List<Claim> claims =
        [
            new(SessionClaimTypes.AuthLevel, authLevel),
            new(SessionClaimTypes.SessionId, Guid.NewGuid().ToString()),
            new(SessionClaimTypes.AccountId, Guid.NewGuid().ToString()),
        ];
        if (grant)
        {
            claims.Add(new(SessionClaimTypes.PlatformGrantId, Guid.NewGuid().ToString()));
        }
        if (membership)
        {
            claims.Add(new(SessionClaimTypes.MembershipId, Guid.NewGuid().ToString()));
        }

        Assert.Equal(expected, PlatformOrganizationAccess.IsAllowed(new ClaimsPrincipal(new ClaimsIdentity(claims, "fixture")), http));
    }

    [Theory]
    [InlineData(PlatformOrganizationAccess.Create, true)]
    [InlineData(PlatformOrganizationAccess.Update, false)]
    [InlineData(PlatformOrganizationAccess.AssignInitialAdmin, false)]
    [InlineData(PlatformOrganizationAccess.RecordSubscription, true)]
    [InlineData(PlatformOrganizationAccess.BrandPrefix + "SaveDraft", true)]
    [InlineData(PlatformOrganizationAccess.BrandPrefix + "Reset", true)]
    [InlineData(PlatformOrganizationAccess.BrandPrefix + "Publish", false)]
    [InlineData("Case.Close", false)]
    public void OnlyInitialWriteActionsAcceptTheEmptyVersion(string operation, bool expected)
    {
        Assert.Equal(expected, FreshActionMfa.IsVersionTag("\"0\"", operation));
    }
}
