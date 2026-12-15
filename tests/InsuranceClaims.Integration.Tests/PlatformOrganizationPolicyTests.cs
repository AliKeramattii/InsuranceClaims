using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Api;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

public sealed class PlatformOrganizationPolicyTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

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
