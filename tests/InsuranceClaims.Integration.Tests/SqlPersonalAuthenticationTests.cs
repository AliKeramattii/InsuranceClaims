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
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FirstSignIn_CreatesOneAccountAndSession_WithoutOrganizationalAccess()
    {
        string connection = schema.RequireConnectionString();
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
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

        string challenge = firstCookies.GetCookies(host.Address)[AuthEndpoints.PersonalChallengeCookie]!.Value;
        SetChallenge(secondCookies, host, challenge);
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
        Assert.Equal(TimeSpan.FromHours(2), session.AbsoluteExpiresAt - session.EstablishedAt);
        Assert.Equal(TimeSpan.FromMinutes(15), session.IdleExpiresAt - session.EstablishedAt);
        Assert.False(await iam.StaffCredentials.AnyAsync(x => x.AccountId == phone.AccountId, Cancel));
        await using AudDbContext aud = AudDbContext.Create(connection);
        string[] actions = await aud.AuditEnvelopes.IgnoreQueryFilters()
            .Where(x => x.ActorAccountId == phone.AccountId).Select(x => x.ActionCode).ToArrayAsync(Cancel);
        Assert.Contains("PersonalAccount.Create", actions);
        Assert.Contains("PersonalOtp.Verify", actions);
        Assert.Contains("Session.SignIn", actions);

        using HttpResponseMessage current = await signedIn.GetAsync(SessionPath, Cancel);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        JsonElement body = await current.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal(AuthLevels.Otp, body.GetProperty("authLevel").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("organizationName").ValueKind);
        using HttpResponseMessage cases = await signedIn.GetAsync("/api/cases", Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, cases.StatusCode);
        host.Clock.Advance(TimeSpan.FromMinutes(16));
        using HttpResponseMessage expired = await signedIn.GetAsync(SessionPath, Cancel);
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
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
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
            Assert.Equal(HttpStatusCode.Forbidden, caseDetails.StatusCode);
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
        await using ApiTestHost host = await ApiTestHost.StartAsync(schema.RequireConnectionString());
        string mobile = NewMobile();
        CookieContainer cookies = new();
        using HttpClient browser = await BrowserAsync(host, cookies);
        using HttpResponseMessage first = await StartAsync(browser, mobile);
        await AssertAcceptedAsync(first);
        string oldCode = host.Codes.Latest;
        string oldChallenge = cookies.GetCookies(host.Address)[AuthEndpoints.PersonalChallengeCookie]!.Value;
        await RejectWrongCodesAsync(oldCode, 2);

        host.Clock.Advance(TimeSpan.FromSeconds(61));
        using HttpResponseMessage replacement = await StartAsync(browser, mobile);
        await AssertAcceptedAsync(replacement);
        string code = host.Codes.Latest;
        CookieContainer replayCookies = new();
        using HttpClient replayBrowser = await BrowserAsync(host, replayCookies);
        SetChallenge(replayCookies, host, oldChallenge);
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
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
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

    private static async Task<HttpClient> BrowserAsync(ApiTestHost host, CookieContainer cookies)
    {
        HttpClient browser = host.Anonymous(cookies);
        await ApiTestHost.AddCsrfTokenAsync(browser);
        return browser;
    }

    private static Task<HttpResponseMessage> StartAsync(HttpClient browser, string mobile) =>
        browser.PostAsJsonAsync(SignInPath, new { mobile }, Cancel);

    private static Task<HttpResponseMessage> CompleteAsync(HttpClient browser, string mobile, string code) =>
        browser.PostAsJsonAsync(OtpPath, new { mobile, code }, Cancel);

    private static void SetChallenge(CookieContainer cookies, ApiTestHost host, string value) =>
        cookies.Add(host.Address, new Cookie(AuthEndpoints.PersonalChallengeCookie, value, "/") { Secure = true });

    private static async Task AssertAcceptedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        string cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"),
            x => x.StartsWith(AuthEndpoints.PersonalChallengeCookie + "=", StringComparison.Ordinal));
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
