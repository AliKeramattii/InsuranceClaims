using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Modules.Iam.Api;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

public sealed partial class SqlAuthenticationTests
{
    private const string StaffSessionPath = "/api/auth/session";
    private const string StaffDomainA = "staff-a.claims.example.test";
    private const string StaffDomainB = "staff-b.example.test";
    private const string StaffSharedHost = "127.0.0.1";
    private const string StaffBrandA = "Synthetic staff brand A";
    private const string StaffBrandB = "Synthetic staff brand B";
    private const string StaffOrganizationA = "Synthetic staff organization A";
    private const string StaffOrganizationB = "Synthetic staff organization B";

    [Fact]
    public async Task StaffDomainsFilterMembershipAndKeepMfaAndSessionsInTheirOwnTenant()
    {
        await using Scenario s = await StartStaffDomainsAsync();
        Guid membershipB = await AddSecondMembershipAsync(s);
        Broker brokerB = s.Data.B.Broker with { AccountId = s.Data.A.Broker.AccountId, MembershipId = membershipB };
        await s.Data.GrantRoleAsync(brokerB, RoleTypes.BrokerageAdmin);
        CookieContainer cookiesA = new();
        CookieContainer cookiesB = new();
        using HttpClient a = await StaffBrowserAsync(s.Host, StaffDomainA, cookiesA);
        using HttpClient b = await StaffBrowserAsync(s.Host, StaffDomainB, cookiesB);

        a.DefaultRequestHeaders.Add("X-Tenant-Id", brokerB.TenantId.ToString());
        a.DefaultRequestHeaders.Add("X-Original-Host", StaffDomainB);
        a.DefaultRequestHeaders.Add("Forwarded", $"host={StaffDomainB};proto=https");
        using HttpResponseMessage forbiddenPath = await a.PostAsJsonAsync("/b/staff-b" + SignInPath, new { }, Cancel);
        await AssertProblemAsync(forbiddenPath, HttpStatusCode.NotFound, "tenant_host_unavailable");
        using HttpResponseMessage wrongMembership = await a.PostAsJsonAsync(
            SignInPath + $"?tenantId={brokerB.TenantId}",
            new
            {
                loginIdentifier = s.Login, password = s.Password, captchaResponse = ApiTestHost.SyntheticCaptcha,
                membershipId = membershipB, tenantId = brokerB.TenantId,
            }, Cancel);
        await AssertProblemAsync(wrongMembership, HttpStatusCode.Unauthorized, "invalid_credentials");
        string problem = await wrongMembership.Content.ReadAsStringAsync(Cancel);
        Assert.DoesNotContain(StaffOrganizationB, problem);
        Assert.DoesNotContain(StaffBrandB, problem);
        Assert.DoesNotContain(membershipB.ToString(), problem);
        Assert.Equal(0, s.Host.Codes.Count);

        using HttpResponseMessage startedA = await s.SignInAsync(a);
        Assert.Equal(HttpStatusCode.Accepted, startedA.StatusCode);
        AssertProtectedCookie(startedA, "__host-ic_signin=");
        string codeA = s.Host.Codes.Latest;
        CopyStaffCookie(s.Host, cookiesA, cookiesB, AuthEndpoints.ChallengeCookie);
        using HttpResponseMessage copiedChallenge = await SendCodeAsync(b, codeA);
        await AssertProblemAsync(copiedChallenge, HttpStatusCode.Unauthorized, "otp_rejected");
        Assert.Equal(0, Assert.Single(await s.ChallengesAsync()).FailedAttemptCount);

        using HttpResponseMessage completedA = await SendCodeAsync(a, codeA);
        Assert.Equal(HttpStatusCode.NoContent, completedA.StatusCode);
        AssertProtectedCookie(completedA, "__host-ic_session=");
        await AssertStaffSessionAsync(a, StaffOrganizationA, StaffBrandA, "Mfa");
        using HttpResponseMessage ownCase = await a.GetAsync($"{Cases}/{s.Data.A.CaseId}", Cancel);
        Assert.Equal(HttpStatusCode.OK, ownCase.StatusCode);
        using HttpResponseMessage otherCase = await a.GetAsync($"{Cases}/{s.Data.B.CaseId}", Cancel);
        await AssertProblemAsync(otherCase, HttpStatusCode.NotFound, "resource_unavailable");

        await ApiTestHost.AddCsrfTokenAsync(a);
        using HttpResponseMessage switchMembership = await s.SignInAsync(a, membershipId: membershipB);
        await AssertProblemAsync(switchMembership, HttpStatusCode.Unauthorized, "invalid_credentials");
        CopyStaffCookie(s.Host, cookiesA, cookiesB, SessionCookie.Name);
        using HttpResponseMessage copiedSession = await b.GetAsync(StaffSessionPath, Cancel);
        await AssertProblemAsync(copiedSession, HttpStatusCode.Unauthorized, "authentication_required");

        using HttpResponseMessage startedB = await s.SignInAsync(b);
        Assert.Equal(HttpStatusCode.Accepted, startedB.StatusCode);
        using HttpResponseMessage completedB = await SendCodeAsync(b, s.Host.Codes.Latest);
        Assert.Equal(HttpStatusCode.NoContent, completedB.StatusCode);
        await AssertStaffSessionAsync(b, StaffOrganizationB, StaffBrandB, "Mfa");

        using HttpResponseMessage signOut = await a.PostAsync("/api/auth/sign-out-all", null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, signOut.StatusCode);
        using HttpResponseMessage signedOutA = await a.GetAsync(StaffSessionPath, Cancel);
        await AssertProblemAsync(signedOutA, HttpStatusCode.Unauthorized, "authentication_required");
        await AssertStaffSessionAsync(b, StaffOrganizationB, StaffBrandB, "Mfa");
        Assert.Equal(brokerB.TenantId, Assert.Single(await s.SessionsAsync(), x => x.SessionState == "Active").StaffTenantId);
    }

    [Fact]
    public async Task StaffPasswordSessionsCannotCrossBetweenSharedHostAndDedicatedDomain()
    {
        await using Scenario s = await StartStaffDomainsAsync(administrator: false);
        CookieContainer cookiesA = new();
        CookieContainer sharedCookies = new();
        using HttpClient a = await StaffBrowserAsync(s.Host, StaffDomainA, cookiesA);
        using HttpClient shared = await StaffBrowserAsync(s.Host, StaffSharedHost, sharedCookies);

        using HttpResponseMessage dedicated = await s.SignInAsync(a);
        Assert.Equal(HttpStatusCode.NoContent, dedicated.StatusCode);
        await AssertStaffSessionAsync(a, StaffOrganizationA, StaffBrandA, "Password");
        CopyStaffCookie(s.Host, cookiesA, sharedCookies, SessionCookie.Name);
        using HttpResponseMessage onSharedHost = await shared.GetAsync(StaffSessionPath, Cancel);
        await AssertProblemAsync(onSharedHost, HttpStatusCode.Unauthorized, "authentication_required");

        using HttpResponseMessage sharedSignIn = await s.SignInAsync(shared);
        Assert.Equal(HttpStatusCode.NoContent, sharedSignIn.StatusCode);
        await AssertStaffSessionAsync(shared, StaffOrganizationA, StaffBrandA, "Password");
        CopyStaffCookie(s.Host, sharedCookies, cookiesA, SessionCookie.Name);
        using HttpResponseMessage onDedicatedHost = await a.GetAsync(StaffSessionPath, Cancel);
        await AssertProblemAsync(onDedicatedHost, HttpStatusCode.Unauthorized, "authentication_required");
        Assert.Equal(0, s.Host.Codes.Count);
    }

    [Fact]
    public async Task DeactivatingAStaffDomainStopsItsSessionAndDoesNotReleaseTheNameOrAffectAnotherTenant()
    {
        await using Scenario s = await StartStaffDomainsAsync();
        foreach (Broker broker in new[] { s.Data.A.Broker, s.Data.B.Broker })
        {
            await s.Data.GrantRoleAsync(broker, RoleTypes.BrokerageAdmin, TenantOperations.ReadDomains, TenantOperations.ManageDomains);
        }

        CookieContainer cookiesA = new();
        CookieContainer cookiesB = new();
        using HttpClient a = await StaffBrowserAsync(s.Host, StaffDomainA, cookiesA);
        using HttpClient b = await StaffBrowserAsync(s.Host, StaffDomainB, cookiesB);
        using HttpResponseMessage starting = await s.SignInAsync(a);
        Assert.Equal(HttpStatusCode.Accepted, starting.StatusCode);
        using HttpResponseMessage signedIn = await SendCodeAsync(a, s.Host.Codes.Latest);
        Assert.Equal(HttpStatusCode.NoContent, signedIn.StatusCode);
        await AssertStaffSessionAsync(a, StaffOrganizationA, StaffBrandA, "Mfa");
        await ApiTestHost.AddCsrfTokenAsync(a);

        const string domains = "/api/organization/domains";
        using HttpResponseMessage list = await a.GetAsync(domains, Cancel);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        JsonElement row = Assert.Single((await ReadBodyAsync(list)).GetProperty("items").EnumerateArray());
        Assert.True(row.GetProperty("isActive").GetBoolean());
        string path = $"{domains}/{row.GetProperty("domainId").GetGuid():D}/deactivate";
        string tag = $"\"{row.GetProperty("version").GetString()}\"";

        using HttpResponseMessage stale = await DeactivateAsync("\"AAAAAAAAAAA\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        await AssertStaffSessionAsync(a, StaffOrganizationA, StaffBrandA, "Mfa");
        using HttpResponseMessage deactivated = await DeactivateAsync(tag);
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.False((await ReadBodyAsync(deactivated)).GetProperty("isActive").GetBoolean());
        Assert.NotEqual(tag, deactivated.Headers.ETag!.ToString());

        using HttpResponseMessage after = await a.GetAsync(StaffSessionPath, Cancel);
        await AssertProblemAsync(after, HttpStatusCode.NotFound, "tenant_host_unavailable");
        CopyStaffCookie(s.Host, cookiesA, cookiesB, SessionCookie.Name);
        using HttpResponseMessage replay = await b.GetAsync(StaffSessionPath, Cancel);
        await AssertProblemAsync(replay, HttpStatusCode.Unauthorized, "authentication_required");

        await using OrgDbContext org = OrgDbContext.Create(schema.RequireConnectionString());
        TenantDomain inactive = await org.TenantDomains.SingleAsync(x => x.Hostname == StaffDomainA, Cancel);
        Assert.False(inactive.IsActive);
        Assert.Equal(s.Data.A.Broker.TenantId, inactive.TenantId);
        Assert.True(await org.TenantDomains.AnyAsync(x => x.Hostname == StaffDomainB && x.IsActive, Cancel));
        var effect = Assert.Single(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "TenantDomain.Deactivate");
        Assert.Equal(inactive.DomainId, effect.ResourceId);
        Assert.Equal(inactive.TenantId, effect.OwnerTenantId);

        async Task<HttpResponseMessage> DeactivateAsync(string etag)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path);
            request.Headers.TryAddWithoutValidation("If-Match", etag);
            return await a.SendAsync(request, Cancel);
        }
    }

    [Fact]
    public async Task MountedStaffMfaAndSessionStayWithinTheResolvedDomain()
    {
        const string mount = "/insuranceclaims";
        await using Scenario s = await StartStaffDomainsAsync(mount: mount);
        CookieContainer cookiesA = new();
        CookieContainer cookiesB = new();
        using HttpClient a = await StaffBrowserAsync(s.Host, StaffDomainA, cookiesA, mount);
        using HttpClient b = await StaffBrowserAsync(s.Host, StaffDomainB, cookiesB, mount);
        using HttpResponseMessage started = await a.PostAsJsonAsync(mount + SignInPath,
            new { loginIdentifier = s.Login, password = s.Password, captchaResponse = ApiTestHost.SyntheticCaptcha }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        AssertProtectedCookie(started, "__host-ic_signin=");
        string code = s.Host.Codes.Latest;
        CopyStaffCookie(s.Host, cookiesA, cookiesB, "__Host-ic_signin");
        using HttpResponseMessage replayOtp = await b.PostAsJsonAsync(mount + OtpPath, new { code }, Cancel);
        await AssertProblemAsync(replayOtp, HttpStatusCode.Unauthorized, "otp_rejected");
        using HttpResponseMessage signedIn = await a.PostAsJsonAsync(mount + OtpPath, new { code }, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, signedIn.StatusCode);
        AssertProtectedCookie(signedIn, "__host-ic_session=");

        using HttpResponseMessage own = await a.GetAsync(mount + StaffSessionPath, Cancel);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.Equal(StaffOrganizationA, (await ReadBodyAsync(own)).GetProperty("organizationName").GetString());
        CopyStaffCookie(s.Host, cookiesA, cookiesB, SessionCookie.Name);
        using HttpResponseMessage foreign = await b.GetAsync(mount + StaffSessionPath, Cancel);
        await AssertProblemAsync(foreign, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage outsideMount = await a.GetAsync(StaffSessionPath, Cancel);
        await AssertProblemAsync(outsideMount, HttpStatusCode.NotFound, "deployment_path_unavailable");
        await ApiTestHost.AddCsrfTokenAsync(a, mount + "/api/auth/antiforgery");
        using HttpResponseMessage signout = await a.PostAsync(mount + "/api/auth/sign-out", null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, signout.StatusCode);
        using HttpResponseMessage signedOut = await a.GetAsync(mount + StaffSessionPath, Cancel);
        await AssertProblemAsync(signedOut, HttpStatusCode.Unauthorized, "authentication_required");
    }

    private async Task<Scenario> StartStaffDomainsAsync(bool administrator = true, string mount = "")
    {
        string connection = schema.RequireConnectionString();
        Scenario scenario = await Scenario.StartAsync(schema, administrator, data => new ApiTestHost.Settings(connection)
        {
            WithProviders = true,
            Configuration =
            {
                ["TenantRouting:ProxyHost"] = "staff-ingress.internal.test",
                ["TenantRouting:TrustedProxies:0"] = "127.0.0.1",
                ["TenantRouting:SharedHosts"] = StaffSharedHost,
                ["TenantRouting:PathBase"] = mount,
                ["AllowedHosts"] = "*",
                ["Branding:Brokerages:staff-a:OrganizationId"] = data.A.Broker.OrganizationId.ToString(),
                ["Branding:Brokerages:staff-a:ProductName"] = StaffBrandA,
                ["Branding:Brokerages:staff-b:OrganizationId"] = data.B.Broker.OrganizationId.ToString(),
                ["Branding:Brokerages:staff-b:ProductName"] = StaffBrandB,
            },
        });
        try
        {
            await using OrgDbContext org = OrgDbContext.Create(connection);
            Broker a = scenario.Data.A.Broker;
            Broker b = scenario.Data.B.Broker;
            org.AddRange(new TenantDomain(StaffDomainA, a.TenantId, true), new TenantDomain(StaffDomainB, b.TenantId, true));
            await org.Organizations.Where(x => x.OrganizationId == a.OrganizationId)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.DisplayName, StaffOrganizationA), Cancel);
            await org.Organizations.Where(x => x.OrganizationId == b.OrganizationId)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.DisplayName, StaffOrganizationB), Cancel);
            await org.SaveChangesAsync(Cancel);
            return scenario;
        }
        catch
        {
            await scenario.DisposeAsync();
            throw;
        }
    }

    private async Task<Guid> AddSecondMembershipAsync(Scenario scenario)
    {
        Guid membership = Guid.NewGuid();
        await using OrgDbContext org = OrgDbContext.Create(schema.RequireConnectionString());
        org.Add(new Membership
        {
            MembershipId = membership,
            AccountId = scenario.Data.A.Broker.AccountId,
            OrganizationId = scenario.Data.B.Broker.OrganizationId,
            MembershipState = "Active",
            EffectiveFrom = Now,
        });
        await org.SaveChangesAsync(Cancel);
        return membership;
    }

    private static async Task<HttpClient> StaffBrowserAsync(ApiTestHost host, string domain, CookieContainer cookies,
        string mount = "")
    {
        HttpClient client = host.Anonymous(cookies);
        client.DefaultRequestHeaders.Host = "staff-ingress.internal.test";
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", domain);
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        await ApiTestHost.AddCsrfTokenAsync(client, mount + "/api/auth/antiforgery");
        return client;
    }

    private static void CopyStaffCookie(ApiTestHost host, CookieContainer source, CookieContainer target, string name)
    {
        string value = source.GetCookies(host.Address)[name]!.Value;
        target.Add(host.Address, new Cookie(name, value, "/") { Secure = true });
    }

    private static async Task AssertStaffSessionAsync(HttpClient client, string organization, string brand, string authLevel)
    {
        using HttpResponseMessage response = await client.GetAsync(StaffSessionPath, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = await ReadBodyAsync(response);
        Assert.Equal(organization, body.GetProperty("organizationName").GetString());
        Assert.Equal(brand, body.GetProperty("brand").GetProperty("productName").GetString());
        Assert.Equal(authLevel, body.GetProperty("authLevel").GetString());
    }
}
