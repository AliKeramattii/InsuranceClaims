using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Iam.Api;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlPersonalAuthenticationTests(SqlSchemaFixture schema)
{
    private const string SignInPath = "/api/auth/personal/sign-in";
    private const string OtpPath = "/api/auth/personal/otp";
    private const string SessionPath = "/api/auth/session";
    private const string ScopeA = "/b/test-a";
    private const string ScopeB = "/b/test-b";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FirstSignIn_CreatesOneAccountAndSession_WithoutOrganizationalAccess()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await HostAsync(connection, data);
        await using IamDbContext iam = IamDbContext.Create(connection);
        string mobile = NewMobile();
        byte[] key = host.Services.GetRequiredService<PhoneProtector>().LookupKey(mobile);
        CookieContainer firstCookies = new();
        CookieContainer secondCookies = new();
        using HttpClient first = await BrowserAsync(host, firstCookies);
        using HttpClient second = await BrowserAsync(host, secondCookies);

        using HttpResponseMessage started = await StartAsync(first, mobile);
        await AssertAcceptedAsync(started);
        Assert.False(await iam.PhoneCredentials.AnyAsync(x => x.NormalizedPhoneKey == key, Cancel));
        using HttpResponseMessage tooSoon = await StartAsync(second, "00" + mobile[1..]);
        await AssertProblemAsync(tooSoon, HttpStatusCode.TooManyRequests, "otp_requested_too_soon");
        Assert.Equal(1, host.Codes.Count);
        string code = host.Codes.Latest;
        using HttpResponseMessage otherBrowser = await CompleteAsync(second, mobile, code);
        await AssertProblemAsync(otherBrowser, HttpStatusCode.Unauthorized, "otp_rejected");

        string challenge = firstCookies.GetCookies(host.Address)[ChallengeName(data.A)]!.Value;
        SetCookie(secondCookies, host, ChallengeName(data.A), challenge);
        HttpResponseMessage[] results = await Task.WhenAll(
            CompleteAsync(first, mobile, code), CompleteAsync(second, "00" + mobile[1..], code));
        using HttpResponseMessage firstResult = results[0];
        using HttpResponseMessage secondResult = results[1];
        HttpClient signedIn = firstResult.StatusCode == HttpStatusCode.NoContent ? first : second;
        Assert.Single(results, x => x.StatusCode == HttpStatusCode.NoContent);
        HttpResponseMessage rejected = Assert.Single(results, x => x.StatusCode == HttpStatusCode.Unauthorized);
        await AssertProblemAsync(rejected, HttpStatusCode.Unauthorized, "otp_rejected");

        PhoneCredential phone = await iam.PhoneCredentials.SingleAsync(x => x.NormalizedPhoneKey == key, Cancel);
        Assert.NotNull(phone.VerifiedAt);
        ReferenceSession session = await iam.ReferenceSessions.SingleAsync(x => x.AccountId == phone.AccountId, Cancel);
        Assert.Equal("Personal", session.ContextKind);
        Assert.Equal(AuthLevels.Otp, session.AuthLevel);
        Assert.Null(session.MembershipId);
        Assert.Null(session.ActingOrganizationId);
        Assert.Equal(data.A.Broker.TenantId, session.PersonalTenantId);
        Assert.Equal(TimeSpan.FromHours(2), session.AbsoluteExpiresAt - session.EstablishedAt);
        Assert.Equal(TimeSpan.FromMinutes(15), session.IdleExpiresAt - session.EstablishedAt);
        Assert.False(await iam.StaffCredentials.AnyAsync(x => x.AccountId == phone.AccountId, Cancel));
        await using AudDbContext aud = AudDbContext.Create(connection);
        string[] actions = await aud.AuditEnvelopes.IgnoreQueryFilters()
            .Where(x => x.ActorAccountId == phone.AccountId).Select(x => x.ActionCode).ToArrayAsync(Cancel);
        Assert.Contains("PersonalAccount.Create", actions);
        Assert.Contains("PersonalOtp.Verify", actions);
        Assert.Contains("Session.SignIn", actions);

        using HttpResponseMessage current = await signedIn.GetAsync(ScopeA + SessionPath, Cancel);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        JsonElement body = await current.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal(AuthLevels.Otp, body.GetProperty("authLevel").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("organizationName").ValueKind);
        using HttpResponseMessage cases = await signedIn.GetAsync("/api/cases", Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, cases.StatusCode);
        host.Clock.Advance(TimeSpan.FromMinutes(16));
        using HttpResponseMessage expired = await signedIn.GetAsync(ScopeA + SessionPath, Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [Theory]
    [InlineData("Current")]
    [InlineData("Conflicted")]
    [InlineData("Suspended")]
    [InlineData("Revoked")]
    [InlineData("Duplicate")]
    public async Task ExistingNumber_HasTheSameChallenge_AndOnlyACurrentUnambiguousActiveBindingCanSignIn(string state)
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await HostAsync(connection, data);
        await using IamDbContext iam = IamDbContext.Create(connection);
        string mobile = NewMobile();
        Guid accountId = data.A.Broker.AccountId;
        PhoneProtector protector = host.Services.GetRequiredService<PhoneProtector>();
        byte[] key = protector.LookupKey(mobile);
        DateTimeOffset now = host.Clock.GetUtcNow();
        iam.PhoneCredentials.Add(PhoneFor(accountId, state is "Conflicted" or "Revoked" ? state : "Current"));
        if (state == "Duplicate")
        {
            iam.PhoneCredentials.Add(PhoneFor(data.B.Broker.AccountId, "Current"));
        }
        if (state == "Suspended")
        {
            await iam.Accounts.Where(x => x.AccountId == accountId)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.AccountStatus, "Suspended"), Cancel);
        }
        await iam.SaveChangesAsync(Cancel);

        using HttpClient browser = await BrowserAsync(host, new CookieContainer());
        using HttpResponseMessage started = await StartAsync(browser, mobile);
        await AssertAcceptedAsync(started);
        using HttpResponseMessage completed = await CompleteAsync(browser, mobile, host.Codes.Latest);
        if (state == "Current")
        {
            Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
            ReferenceSession session = await iam.ReferenceSessions.SingleAsync(x => x.AccountId == accountId, Cancel);
            Assert.Null(session.MembershipId);
            using HttpResponseMessage caseDetails = await browser.GetAsync($"/api/cases/{data.A.CaseId}", Cancel);
            Assert.Equal(HttpStatusCode.Unauthorized, caseDetails.StatusCode);
        }
        else
        {
            await AssertProblemAsync(completed, HttpStatusCode.Unauthorized, "otp_rejected");
            Assert.False(completed.Headers.Contains("Set-Cookie"));
            Assert.False(await iam.ReferenceSessions.AnyAsync(x => x.AccountId == accountId, Cancel));
        }
        Assert.Equal(state == "Duplicate" ? 2 : 1,
            await iam.PhoneCredentials.CountAsync(x => x.NormalizedPhoneKey == key, Cancel));

        PhoneCredential PhoneFor(Guid account, string bindingState)
        {
            Guid id = Guid.NewGuid();
            return new PhoneCredential
            {
                PhoneCredentialId = id, AccountId = account, ProtectedPhone = protector.Protect(id, mobile),
                NormalizedPhoneKey = key, BindingState = bindingState, VerifiedAt = now, ValidFrom = now,
                RevokedAt = bindingState == "Revoked" ? now : null,
            };
        }
    }

    [Fact]
    public async Task Resend_RevokesThePreviousGenerationAndCarriesFailuresIntoLockout()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await HostAsync(connection, data);
        string mobile = NewMobile();
        CookieContainer cookies = new();
        using HttpClient browser = await BrowserAsync(host, cookies);
        using HttpResponseMessage first = await StartAsync(browser, mobile);
        await AssertAcceptedAsync(first);
        string oldCode = host.Codes.Latest;
        string oldChallenge = cookies.GetCookies(host.Address)[ChallengeName(data.A)]!.Value;
        await RejectWrongCodesAsync(oldCode, 2);

        host.Clock.Advance(TimeSpan.FromSeconds(61));
        using HttpResponseMessage replacement = await StartAsync(browser, mobile);
        await AssertAcceptedAsync(replacement);
        string code = host.Codes.Latest;
        CookieContainer replayCookies = new();
        using HttpClient replayBrowser = await BrowserAsync(host, replayCookies);
        SetCookie(replayCookies, host, ChallengeName(data.A), oldChallenge);
        using HttpResponseMessage replaced = await CompleteAsync(replayBrowser, mobile, oldCode);
        await AssertProblemAsync(replaced, HttpStatusCode.Unauthorized, "otp_rejected");
        await RejectWrongCodesAsync(code, 3);

        using HttpResponseMessage right = await CompleteAsync(browser, mobile, code);
        await AssertProblemAsync(right, HttpStatusCode.Unauthorized, "otp_rejected");
        using HttpResponseMessage locked = await StartAsync(browser, mobile);
        await AssertProblemAsync(locked, HttpStatusCode.TooManyRequests, "otp_temporarily_locked");

        async Task RejectWrongCodesAsync(string correct, int count)
        {
            string wrong = ((int.Parse(correct, CultureInfo.InvariantCulture) + 1) % 1_000_000)
                .ToString("D6", CultureInfo.InvariantCulture);
            for (int attempt = 0; attempt < count; attempt++)
            {
                using HttpResponseMessage response = await CompleteAsync(browser, mobile, wrong);
                await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "otp_rejected");
            }
        }
    }

    [Fact]
    public async Task ExpiredCodeAndFailedDelivery_CannotEstablishAnAccount()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await HostAsync(connection, data);
        await using IamDbContext iam = IamDbContext.Create(connection);
        string mobile = NewMobile();
        byte[] key = host.Services.GetRequiredService<PhoneProtector>().LookupKey(mobile);
        using HttpClient browser = await BrowserAsync(host, new CookieContainer());
        using HttpResponseMessage started = await StartAsync(browser, mobile);
        await AssertAcceptedAsync(started);
        host.Clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        using HttpResponseMessage expired = await CompleteAsync(browser, mobile, host.Codes.Latest);
        await AssertProblemAsync(expired, HttpStatusCode.Unauthorized, "otp_rejected");

        host.Codes.Fails = true;
        using HttpResponseMessage failed = await StartAsync(browser, mobile);
        await AssertProblemAsync(failed, HttpStatusCode.ServiceUnavailable, "authentication_unavailable");
        Assert.False(failed.Headers.Contains("Set-Cookie"));
        Assert.False(await iam.PhoneCredentials.AnyAsync(x => x.NormalizedPhoneKey == key, Cancel));
        Assert.False(await iam.AuthenticationChallenges.AnyAsync(
            x => x.PersonalPhoneKey == key && x.ChallengeState == "Active", Cancel));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoTenantsKeepOtpCookiesSessionsAndBrandIndependent(bool dedicatedDomains)
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        string hostA = $"a-{Guid.NewGuid():N}.example.test";
        string hostB = $"b-{Guid.NewGuid():N}.example.test";
        if (dedicatedDomains)
        {
            await using OrgDbContext org = OrgDbContext.Create(connection);
            org.AddRange(new TenantDomain(hostA, data.A.Broker.TenantId, true),
                new TenantDomain(hostB, data.B.Broker.TenantId, true));
            await org.SaveChangesAsync(Cancel);
        }

        await using ApiTestHost host = await HostAsync(connection, data, proxy: dedicatedDomains);
        await using IamDbContext iam = IamDbContext.Create(connection);
        string mobile = NewMobile();
        Guid phoneId = Guid.NewGuid();
        PhoneProtector phones = host.Services.GetRequiredService<PhoneProtector>();
        DateTimeOffset now = host.Clock.GetUtcNow();
        iam.PhoneCredentials.Add(new PhoneCredential
        {
            PhoneCredentialId = phoneId, AccountId = data.A.Broker.AccountId, NormalizedPhoneKey = phones.LookupKey(mobile),
            ProtectedPhone = phones.Protect(phoneId, mobile), BindingState = "Current", VerifiedAt = now, ValidFrom = now,
        });
        await iam.SaveChangesAsync(Cancel);

        string scopeA = dedicatedDomains ? string.Empty : ScopeA;
        string scopeB = dedicatedDomains ? string.Empty : ScopeB;
        CookieContainer cookiesA = new();
        CookieContainer cookiesB = dedicatedDomains ? new() : cookiesA;
        using HttpClient a = await TenantBrowserAsync(cookiesA, scopeA, hostA);
        using HttpClient b = await TenantBrowserAsync(cookiesB, scopeB, hostB);
        using HttpResponseMessage startA = await StartAsync(a, mobile, scopeA);
        await AssertAcceptedAsync(startA);
        string codeA = host.Codes.Latest;
        string challengeA = IssuedCookie(startA, ChallengeName(data.A));

        // Even if a browser presents A's challenge under B's name, B cannot consume it.
        SetCookie(cookiesB, host, ChallengeName(data.B), challengeA);
        using HttpResponseMessage wrongOtp = await CompleteAsync(b, mobile, codeA, scopeB);
        await AssertProblemAsync(wrongOtp, HttpStatusCode.Unauthorized, "otp_rejected");
        using HttpResponseMessage startB = await b.PostAsJsonAsync(scopeB + SignInPath,
            new { mobile, tenantId = data.A.Broker.TenantId }, Cancel);
        await AssertAcceptedAsync(startB);
        string codeB = host.Codes.Latest;
        Assert.NotEqual(ChallengeName(data.A), ChallengeName(data.B));

        using HttpResponseMessage completedA = await CompleteAsync(a, mobile, codeA, scopeA);
        Assert.Equal(HttpStatusCode.NoContent, completedA.StatusCode);
        string sessionA = IssuedCookie(completedA, SessionCookie.PersonalCookieName(Destination(data.A)));
        SetCookie(cookiesB, host, SessionCookie.PersonalCookieName(Destination(data.B)), sessionA);
        using HttpResponseMessage stolen = await b.GetAsync(scopeB + SessionPath, Cancel);
        await AssertProblemAsync(stolen, HttpStatusCode.Unauthorized, "authentication_required");
        await ApiTestHost.AddCsrfTokenAsync(b, scopeB + "/api/auth/antiforgery");
        using HttpResponseMessage completedB = await b.PostAsJsonAsync(scopeB + OtpPath,
            new { mobile, code = codeB, tenantId = data.A.Broker.TenantId }, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, completedB.StatusCode);

        await AssertBrandAsync(a, scopeA, "Synthetic brand A");
        await AssertBrandAsync(b, scopeB, "Synthetic brand B");
        if (dedicatedDomains)
        {
            using HttpResponseMessage privateResource = await a.GetAsync("/api/cases", Cancel);
            Assert.Equal(HttpStatusCode.Forbidden, privateResource.StatusCode);
        }

        await ApiTestHost.AddCsrfTokenAsync(a, scopeA + "/api/auth/antiforgery");
        using HttpResponseMessage signOut = await a.PostAsync(scopeA + "/api/auth/sign-out-all", null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, signOut.StatusCode);
        using HttpResponseMessage signedOut = await a.GetAsync(scopeA + SessionPath, Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, signedOut.StatusCode);
        await AssertBrandAsync(b, scopeB, "Synthetic brand B");
        ReferenceSession[] sessions = await iam.ReferenceSessions
            .Where(x => x.AccountId == data.A.Broker.AccountId).ToArrayAsync(Cancel);
        Assert.Equal(2, sessions.Length);
        Assert.All(sessions, session => Assert.Null(session.MembershipId));
        Assert.Equal(data.B.Broker.TenantId, Assert.Single(sessions, x => x.SessionState == "Active").PersonalTenantId);

        async Task<HttpClient> TenantBrowserAsync(CookieContainer cookies, string scope, string domain)
        {
            HttpClient client = host.Anonymous(cookies);
            if (dedicatedDomains)
            {
                client.DefaultRequestHeaders.Host = "ingress.internal.test";
                client.DefaultRequestHeaders.Add("X-Forwarded-Host", domain);
                client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
            }
            else if (scope == ScopeB)
            {
                client.DefaultRequestHeaders.Add("X-Forwarded-Host", hostA);
                client.DefaultRequestHeaders.Add("X-Tenant-Id", data.A.Broker.TenantId.ToString());
            }
            await ApiTestHost.AddCsrfTokenAsync(client, scope + "/api/auth/antiforgery");
            return client;
        }
    }

    private static async Task AssertBrandAsync(HttpClient browser, string scope, string brand)
    {
        using HttpResponseMessage response = await browser.GetAsync(scope + SessionPath, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = await ReadBodyAsync(response);
        Assert.Equal(AuthLevels.Otp, body.GetProperty("authLevel").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("organizationName").ValueKind);
        Assert.Equal(brand, body.GetProperty("brand").GetProperty("productName").GetString());
        Assert.Equal(3, body.EnumerateObject().Count());
    }

    private static string IssuedCookie(HttpResponseMessage response, string name) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie"), x => x.StartsWith(name + "=", StringComparison.Ordinal))
            .Split(';', 2)[0][(name.Length + 1)..];

    private static async Task<HttpClient> BrowserAsync(ApiTestHost host, CookieContainer cookies, string scope = ScopeA)
    {
        HttpClient browser = host.Anonymous(cookies);
        await ApiTestHost.AddCsrfTokenAsync(browser, scope + "/api/auth/antiforgery");
        return browser;
    }

    private static Task<HttpResponseMessage> StartAsync(HttpClient browser, string mobile, string scope = ScopeA) =>
        browser.PostAsJsonAsync(scope + SignInPath, new { mobile }, Cancel);

    private static Task<HttpResponseMessage> CompleteAsync(HttpClient browser, string mobile, string code, string scope = ScopeA) =>
        browser.PostAsJsonAsync(scope + OtpPath, new { mobile, code }, Cancel);

    private static void SetCookie(CookieContainer cookies, ApiTestHost host, string name, string value) =>
        cookies.Add(host.Address, new Cookie(name, value, "/") { Secure = true });

    private static PersonalTenantContext Destination(SeededTenant tenant) =>
        new(tenant.Broker.TenantId, tenant.Broker.OrganizationId, "Synthetic tenant");

    private static string ChallengeName(SeededTenant tenant) => AuthEndpoints.PersonalChallengeName(Destination(tenant));

    private static Task<ApiTestHost> HostAsync(string connection, TwoTenants data, bool proxy = false)
    {
        Dictionary<string, string> configuration = new()
        {
            ["Branding:Brokerages:test-a:OrganizationId"] = data.A.Broker.OrganizationId.ToString(),
            ["Branding:Brokerages:test-a:ProductName"] = "Synthetic brand A",
            ["Branding:Brokerages:test-b:OrganizationId"] = data.B.Broker.OrganizationId.ToString(),
            ["Branding:Brokerages:test-b:ProductName"] = "Synthetic brand B",
        };
        if (proxy)
        {
            configuration["TenantRouting:ProxyHost"] = "ingress.internal.test";
            configuration["TenantRouting:TrustedProxies:0"] = "127.0.0.1";
            configuration["AllowedHosts"] = "*";
        }

        return ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            WithProviders = true,
            Configuration = configuration,
        });
    }

    private static async Task AssertAcceptedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        string cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"),
            x => x.StartsWith(AuthEndpoints.PersonalChallengeCookie + "_", StringComparison.Ordinal));
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal("expiresAt", Assert.Single(body.EnumerateObject()).Name);
    }

    // The test delivery adapter never sends SMS. Use an unassigned country code.
    private static string NewMobile() => "+999" + RandomNumberGenerator.GetInt32(1_000_000_000)
        .ToString("D9", CultureInfo.InvariantCulture);
}
