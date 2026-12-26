using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Staff sign-in, one-time codes, sessions and CSRF over HTTPS on the real database (AC-T032-04 and
/// AC-T032-05). Only the CAPTCHA and SMS providers are stand-ins, and time is moved by the test.
/// </summary>
[Collection(SqlSchemaCollection.Name)]
public sealed partial class SqlAuthenticationTests(SqlSchemaFixture schema)
{
    private const string SignInPath = "/api/auth/staff/sign-in";
    private const string OtpPath = "/api/auth/staff/otp";
    private const string SignOutPath = "/api/auth/sign-out";
    private const string Cases = "/api/cases";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FreshCodeFromRegisteredPhoneIsBoundToOneCaseActionAndConsumedOnce()
    {
        await using Scenario s = await Scenario.StartAsync(schema, administrator: false);
        var owner = s.Data.A.Broker;
        await s.Data.GrantRoleAsync(owner, RoleTypes.Broker, TenantOperations.ReopenCases, TenantOperations.CloseCases);
        await s.Data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET State = 'Closed' WHERE CaseId = @id", s.Data.A.CaseId);
        using HttpClient broker = await s.Host.SignedInAsync(owner.AccountId, owner.MembershipId, owner.OrganizationId);
        string version = await s.Data.ETagAsync(s.Data.A);
        using HttpResponseMessage start = await broker.PostAsJsonAsync("/api/auth/fresh-action",
            new { operation = "Case.Reopen", caseId = s.Data.A.CaseId, version, captchaResponse = ApiTestHost.SyntheticCaptcha },
            Cancel);
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        AssertProtectedCookie(start, "__host-ic_fresh_action=");
        string code = s.Host.Codes.Latest;
        string path = $"/api/cases/{s.Data.A.CaseId}";

        async Task<HttpResponseMessage> UseAsync(string action, object body)
        {
            using HttpRequestMessage request = new(HttpMethod.Post, path + action) { Content = JsonContent.Create(body) };
            request.Headers.TryAddWithoutValidation("If-Match", version);
            request.Headers.TryAddWithoutValidation(FreshActionMfa.CodeHeader, code);
            return await broker.SendAsync(request, Cancel);
        }

        using HttpResponseMessage wrongAction = await UseAsync("/close",
            new { reason = "Synthetic", evidenceDocumentId = Guid.NewGuid(), evidenceVersionId = Guid.NewGuid() });
        await AssertProblemAsync(wrongAction, HttpStatusCode.Forbidden, "fresh_mfa_required");
        using HttpResponseMessage accepted = await UseAsync("/reopen", new { reason = "Synthetic" });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        using HttpResponseMessage reused = await UseAsync("/reopen", new { reason = "Synthetic" });
        await AssertProblemAsync(reused, HttpStatusCode.Forbidden, "fresh_mfa_required");
    }

    [Fact]
    public async Task PasswordAndCode_StartASession_ThatReachesOnlyItsOwnTenant()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        CookieContainer cookies = new();
        using HttpClient browser = await s.BrowserAsync(cookies);

        using HttpResponseMessage started = await s.SignInAsync(browser);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        AssertProtectedCookie(started, "__host-ic_signin=");
        Assert.Null(cookies.GetCookies(s.Host.Address)[SessionCookie.Name]);

        using HttpResponseMessage completed = await SendCodeAsync(browser, s.Host.Codes.Latest);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        AssertProtectedCookie(completed, "__host-ic_session=");

        using HttpResponseMessage own = await browser.GetAsync($"{Cases}/{s.Data.A.CaseId}", Cancel);
        using HttpResponseMessage foreign = await browser.GetAsync($"{Cases}/{s.Data.B.CaseId}", Cancel);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "resource_unavailable");

        ReferenceSession session = Assert.Single(await s.SessionsAsync());
        Assert.Equal("Organization", session.ContextKind);
        Assert.Equal(s.Data.A.Broker.MembershipId, session.MembershipId);
        Assert.Equal(TimeSpan.FromHours(8), session.AbsoluteExpiresAt - session.EstablishedAt);
    }

    /// <summary>The product's own question instead of the stand-in: it changes nothing about the lockout behind it.</summary>
    [Fact]
    public async Task WithTheBuiltInCaptcha_EachAnswerIsGoodOnce_AndTheLockoutStays()
    {
        await using Scenario s = await Scenario.StartAsync(schema, settings: _ => new(schema.RequireConnectionString())
        {
            WithProviders = true,
            ConfigureServices = SumCaptchaTests.UseBuiltIn,
        });
        using HttpClient browser = await s.BrowserAsync();
        string first = await SumCaptchaTests.SolveAsync(browser);
        using HttpResponseMessage started = await s.SignInAsync(browser, captcha: first);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        using HttpResponseMessage completed = await SendCodeAsync(browser, s.Host.Codes.Latest);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);

        using HttpClient other = await s.BrowserAsync();
        using HttpResponseMessage replayed = await s.SignInAsync(other, password: "Synthetic-wrong-password", captcha: first);
        await AssertProblemAsync(replayed, HttpStatusCode.BadRequest, "captcha_rejected");
        using HttpResponseMessage wrongSum = await s.SignInAsync(other, captcha: await SumCaptchaTests.SolveAsync(other, offBy: 1));
        await AssertProblemAsync(wrongSum, HttpStatusCode.BadRequest, "captcha_rejected");
        Assert.Equal(0, (await s.CredentialAsync()).FailedSignInCount);

        for (int attempt = 0; attempt < AuthenticationPolicy.MaxConsecutiveFailures; attempt++)
        {
            using HttpResponseMessage wrong = await s.SignInAsync(
                other, password: "Synthetic-wrong-password", captcha: await SumCaptchaTests.SolveAsync(other));
            await AssertProblemAsync(wrong, HttpStatusCode.Unauthorized, "invalid_credentials");
        }

        using HttpResponseMessage locked = await s.SignInAsync(other, captcha: await SumCaptchaTests.SolveAsync(other));
        await AssertProblemAsync(locked, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.NotNull((await s.CredentialAsync()).LockedUntil);
        Assert.Equal(1, s.Host.Codes.Count);
    }

    [Fact]
    public async Task WrongPasswordAndUnknownUser_GetTheSameAnswer()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();

        using HttpResponseMessage wrong = await s.SignInAsync(browser, password: "Synthetic-wrong-password");
        using HttpResponseMessage unknown = await s.SignInAsync(browser, login: $"nobody-{Guid.NewGuid():N}@example.invalid");

        await AssertProblemAsync(wrong, HttpStatusCode.Unauthorized, "invalid_credentials");
        await AssertProblemAsync(unknown, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Equal(0, s.Host.Codes.Count);
    }

    [Fact]
    public async Task LockedAccount_RefusesEvenTheRightPassword_ForFifteenMinutes()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        for (int attempt = 0; attempt < 5; attempt++)
        {
            using HttpResponseMessage wrong = await s.SignInAsync(browser, password: "Synthetic-wrong-password");
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        using HttpResponseMessage locked = await s.SignInAsync(browser);

        await AssertProblemAsync(locked, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Equal(0, s.Host.Codes.Count);
        Assert.NotNull((await s.CredentialAsync()).LockedUntil);

        s.Host.Clock.Advance(TimeSpan.FromMinutes(14));
        using HttpResponseMessage stillLocked = await s.SignInAsync(browser);
        Assert.Equal(HttpStatusCode.Unauthorized, stillLocked.StatusCode);

        s.Host.Clock.Advance(TimeSpan.FromMinutes(1.1));
        using HttpResponseMessage after = await s.SignInAsync(browser);

        Assert.Equal(HttpStatusCode.Accepted, after.StatusCode);
        StaffCredential credential = await s.CredentialAsync();
        Assert.Equal(0, credential.FailedSignInCount);
        Assert.Null(credential.LockedUntil);
    }

    [Fact]
    public async Task RightPassword_ResetsTheCountOfWrongOnes()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        for (int attempt = 0; attempt < 4; attempt++)
        {
            using HttpResponseMessage wrong = await s.SignInAsync(browser, password: "Synthetic-wrong-password");
        }

        using HttpResponseMessage right = await s.SignInAsync(browser);

        Assert.Equal(HttpStatusCode.Accepted, right.StatusCode);
        Assert.Equal(0, (await s.CredentialAsync()).FailedSignInCount);
    }

    [Theory]
    [InlineData("UPDATE dbo.Iam_Account SET AccountStatus = 'Suspended' WHERE AccountId = @id;")]
    [InlineData("UPDATE dbo.Iam_StaffCredential SET CredentialState = 'Suspended' WHERE AccountId = @id;")]
    [InlineData("UPDATE dbo.Iam_PhoneCredential SET VerifiedAt = NULL WHERE AccountId = @id;")]
    [InlineData("UPDATE dbo.Org_Membership SET MembershipState = 'Suspended' WHERE AccountId = @id;")]
    public async Task AccountThatMayNotSignIn_GetsNoCode(string change)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        await s.Data.ExecuteAsync(change, s.Data.A.Broker.AccountId);
        using HttpClient browser = await s.BrowserAsync();

        using HttpResponseMessage response = await s.SignInAsync(browser);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Equal(0, s.Host.Codes.Count);
    }

    [Fact]
    public async Task ReusedCode_IsRejected()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        CookieContainer cookies = new();
        using HttpClient browser = await s.BrowserAsync(cookies);
        using HttpResponseMessage started = await s.SignInAsync(browser);
        string challenge = cookies.GetCookies(s.Host.Address)["__Host-ic_signin"]!.Value;
        string code = s.Host.Codes.Latest;
        using HttpResponseMessage first = await SendCodeAsync(browser, code);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);

        // A replay with everything the first attempt had, as someone who copied it would send it.
        CookieContainer copied = new();
        using HttpClient replay = await s.BrowserAsync(copied);
        copied.Add(s.Host.Address, new Cookie("__Host-ic_signin", challenge, "/") { Secure = true });
        using HttpResponseMessage second = await SendCodeAsync(replay, code);

        await AssertProblemAsync(second, HttpStatusCode.Unauthorized, "otp_rejected");
        Assert.Single(await s.SessionsAsync());
    }

    [Fact]
    public async Task ExpiredCode_IsRejected()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await s.SignInAsync(browser);

        s.Host.Clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));
        using HttpResponseMessage response = await SendCodeAsync(browser, s.Host.Codes.Latest);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "otp_rejected");
        Assert.Empty(await s.SessionsAsync());
    }

    [Fact]
    public async Task CodeFromAnotherBrowser_IsRejected()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await s.SignInAsync(browser);
        using HttpClient other = await s.BrowserAsync();

        using HttpResponseMessage stolen = await SendCodeAsync(other, s.Host.Codes.Latest);
        using HttpResponseMessage rightful = await SendCodeAsync(browser, s.Host.Codes.Latest);

        await AssertProblemAsync(stolen, HttpStatusCode.Unauthorized, "otp_rejected");
        Assert.Equal(HttpStatusCode.NoContent, rightful.StatusCode);
    }

    [Fact]
    public async Task FiveWrongCodes_CloseTheCode_AndNoNewOneForFifteenMinutes()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await s.SignInAsync(browser);
        string code = s.Host.Codes.Latest;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            using HttpResponseMessage wrong = await SendCodeAsync(browser, Different(code));
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        using HttpResponseMessage right = await SendCodeAsync(browser, code);
        s.Host.Clock.Advance(TimeSpan.FromMinutes(2));
        using HttpResponseMessage another = await s.SignInAsync(browser);

        await AssertProblemAsync(right, HttpStatusCode.Unauthorized, "otp_rejected");
        await AssertProblemAsync(another, HttpStatusCode.TooManyRequests, "otp_temporarily_locked");
        Assert.Equal(1, s.Host.Codes.Count);

        s.Host.Clock.Advance(TimeSpan.FromMinutes(13.1));
        using HttpResponseMessage after = await s.SignInAsync(browser);
        using HttpResponseMessage completed = await SendCodeAsync(browser, s.Host.Codes.Latest);

        Assert.Equal(HttpStatusCode.Accepted, after.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
    }

    [Fact]
    public async Task NewCode_ReplacesTheOldOne_AndKeepsTheCountOfWrongCodes()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        CookieContainer cookies = new();
        using HttpClient browser = await s.BrowserAsync(cookies);
        using HttpResponseMessage first = await s.SignInAsync(browser);
        string oldCode = s.Host.Codes.Latest;
        string oldChallenge = cookies.GetCookies(s.Host.Address)["__Host-ic_signin"]!.Value;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            using HttpResponseMessage wrong = await SendCodeAsync(browser, Different(oldCode));
        }

        s.Host.Clock.Advance(TimeSpan.FromSeconds(61));
        using HttpResponseMessage second = await s.SignInAsync(browser);
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        string newCode = s.Host.Codes.Latest;

        CookieContainer copied = new();
        using HttpClient holder = await s.BrowserAsync(copied);
        copied.Add(s.Host.Address, new Cookie("__Host-ic_signin", oldChallenge, "/") { Secure = true });
        using HttpResponseMessage replaced = await SendCodeAsync(holder, oldCode);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            using HttpResponseMessage wrong = await SendCodeAsync(browser, Different(newCode));
        }

        // Three wrong codes before and two after are five: the new code is closed too.
        using HttpResponseMessage right = await SendCodeAsync(browser, newCode);

        await AssertProblemAsync(replaced, HttpStatusCode.Unauthorized, "otp_rejected");
        await AssertProblemAsync(right, HttpStatusCode.Unauthorized, "otp_rejected");
        Assert.Empty(await s.SessionsAsync());
    }

    [Fact]
    public async Task AnotherCodeWithinSixtySeconds_Is429_AndTheFirstStillWorks()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage first = await s.SignInAsync(browser);

        using HttpResponseMessage again = await s.SignInAsync(browser);
        using HttpResponseMessage completed = await SendCodeAsync(browser, s.Host.Codes.Latest);

        await AssertProblemAsync(again, HttpStatusCode.TooManyRequests, "otp_requested_too_soon");
        Assert.Equal(1, s.Host.Codes.Count);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
    }

    [Fact]
    public async Task FailedDelivery_Is503_AndLeavesNoUsableCode()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        s.Host.Codes.Fails = true;
        using HttpClient browser = await s.BrowserAsync();

        using HttpResponseMessage response = await s.SignInAsync(browser);

        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "authentication_unavailable");
        Assert.All(await s.ChallengesAsync(), challenge => Assert.Equal("Revoked", challenge.ChallengeState));
        Assert.DoesNotContain("Synthetic provider failure", s.Host.Logs.All, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MembershipLostBetweenPasswordAndCode_StartsNoSession()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await s.SignInAsync(browser);

        await s.Data.ExecuteAsync(
            "UPDATE dbo.Org_Membership SET MembershipState = 'Inactive' WHERE MembershipId = @id;",
            s.Data.A.Broker.MembershipId);
        using HttpResponseMessage response = await SendCodeAsync(browser, s.Host.Codes.Latest);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "otp_rejected");
        Assert.Empty(await s.SessionsAsync());
    }

    [Fact]
    public async Task TwoMemberships_MustBeChosen_AndOnlyAnOwnOneIsAccepted()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        Guid second = Guid.NewGuid();
        await using (OrgDbContext org = OrgDbContext.Create(schema.RequireConnectionString()))
        {
            org.Add(new Membership
            {
                MembershipId = second,
                AccountId = s.Data.A.Broker.AccountId,
                OrganizationId = s.Data.B.Broker.OrganizationId,
                MembershipState = "Active",
                EffectiveFrom = Now,
            });
            await org.SaveChangesAsync(Cancel);
        }

        using HttpClient browser = await s.BrowserAsync();

        using HttpResponseMessage unchosen = await s.SignInAsync(browser);
        using HttpResponseMessage foreign = await s.SignInAsync(browser, membershipId: s.Data.B.Broker.MembershipId);
        using HttpResponseMessage chosen = await s.SignInAsync(browser, membershipId: second);
        using HttpResponseMessage completed = await SendCodeAsync(browser, s.Host.Codes.Latest);

        await AssertProblemAsync(unchosen, HttpStatusCode.Conflict, "membership_selection_required");
        Assert.Equal(2, (await ReadBodyAsync(unchosen)).GetProperty("memberships").GetArrayLength());
        await AssertProblemAsync(foreign, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Equal(HttpStatusCode.Accepted, chosen.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        Assert.Equal(second, Assert.Single(await s.SessionsAsync()).MembershipId);
    }

    [Fact]
    public async Task IdleSession_EndsAfterThirtyMinutes_AndStaysEnded()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync();

        foreach (int minutes in (int[])[29, 29])
        {
            s.Host.Clock.Advance(TimeSpan.FromMinutes(minutes));
            using HttpResponseMessage active = await client.GetAsync(Cases, Cancel);
            Assert.Equal(HttpStatusCode.OK, active.StatusCode);
        }

        s.Host.Clock.Advance(TimeSpan.FromMinutes(31));
        using HttpResponseMessage idle = await client.GetAsync(Cases, Cancel);

        await AssertProblemAsync(idle, HttpStatusCode.Unauthorized, "authentication_required");
        Assert.Equal("Expired", Assert.Single(await s.SessionsAsync()).SessionState);
    }

    [Fact]
    public async Task SessionPastItsAbsoluteLimit_IsRefused_HoweverActive()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync();
        using HttpResponseMessage before = await client.GetAsync(Cases, Cancel);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        // Moves the record into the past, so that only the server-side limit can refuse it.
        await s.Data.ExecuteAsync(
            """
            UPDATE dbo.Iam_ReferenceSession
            SET EstablishedAt = DATEADD(hour, -8, TODATETIMEOFFSET(SYSUTCDATETIME(), 0)),
                AbsoluteExpiresAt = DATEADD(second, -1, TODATETIMEOFFSET(SYSUTCDATETIME(), 0)),
                IdleExpiresAt = DATEADD(second, -1, TODATETIMEOFFSET(SYSUTCDATETIME(), 0))
            WHERE AccountId = @id;
            """,
            s.Data.A.Broker.AccountId);
        using HttpResponseMessage after = await client.GetAsync(Cases, Cancel);

        await AssertProblemAsync(after, HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Theory]
    [InlineData("UPDATE dbo.Iam_Account SET AccountStatus = 'Suspended' WHERE AccountId = @id;")]
    [InlineData("UPDATE dbo.Iam_Account SET SecurityGeneration = SecurityGeneration + 1 WHERE AccountId = @id;")]
    [InlineData("UPDATE dbo.Iam_ReferenceSession SET SessionState = 'Revoked' WHERE AccountId = @id;")]
    public async Task Revocation_ClosesTheNextRequest(string change)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync();
        using HttpResponseMessage before = await client.GetAsync(Cases, Cancel);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        await s.Data.ExecuteAsync(change, s.Data.A.Broker.AccountId);
        using HttpResponseMessage after = await client.GetAsync(Cases, Cancel);

        await AssertProblemAsync(after, HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Fact]
    public async Task SignOut_EndsTheSession_EvenForACopyOfTheCookie()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        CookieContainer cookies = new();
        using HttpClient browser = await s.SignInCompletelyAsync(cookies);
        CookieContainer copied = new();
        copied.Add(s.Host.Address, new Cookie(
            SessionCookie.Name, cookies.GetCookies(s.Host.Address)[SessionCookie.Name]!.Value, "/") { Secure = true });
        using HttpClient copy = s.Host.Anonymous(copied);
        using HttpResponseMessage before = await copy.GetAsync(Cases, Cancel);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        using HttpResponseMessage signedOut = await browser.PostAsync(SignOutPath, null, Cancel);
        using HttpResponseMessage after = await copy.GetAsync(Cases, Cancel);

        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);
        await AssertProblemAsync(after, HttpStatusCode.Unauthorized, "authentication_required");
        Assert.Equal("Revoked", Assert.Single(await s.SessionsAsync()).SessionState);
    }

    [Fact]
    public async Task SignOutAll_RevokesOtherDevicesForThatAccountOnly()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient caller = await s.SignedInAsync();
        using HttpClient otherDevice = await s.SignedInAsync();
        var otherAccount = s.Data.B.Broker;
        using HttpClient unaffected = await s.Host.SignedInAsync(
            otherAccount.AccountId, otherAccount.MembershipId, otherAccount.OrganizationId);

        using HttpResponseMessage signedOut = await caller.PostAsync("/api/auth/sign-out-all", null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);

        using HttpResponseMessage revoked = await otherDevice.GetAsync(Cases, Cancel);
        await AssertProblemAsync(revoked, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage other = await unaffected.GetAsync("/api/auth/session", Cancel);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        Assert.Collection(await s.SessionsAsync(),
            session => Assert.Equal("SignOutAll", session.RevocationReasonCode),
            session => Assert.Equal("SignOutAll", session.RevocationReasonCode));

        using HttpClient newDevice = await s.SignedInAsync();
        using HttpResponseMessage fresh = await newDevice.GetAsync(Cases, Cancel);
        Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
    }

    [Fact]
    public async Task SigningInAgain_ReplacesTheBrowsersSession()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.SignInCompletelyAsync(new CookieContainer());

        using HttpResponseMessage started = await s.SignInAsync(browser);
        using HttpResponseMessage completed = await SendCodeAsync(browser, s.Host.Codes.Latest);

        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        Assert.Equal(["Active", "Rotated"], (await s.SessionsAsync()).Select(x => x.SessionState).Order());
    }

    [Fact]
    public async Task MissingCsrfToken_ChangesNothing()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync();
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        string facts = $"{Cases}/{s.Data.A.CaseId}/accident-facts";

        using HttpResponseMessage update = await client.PutAsJsonAsync(
            facts, new { manualAddress = "Synthetic forged address" }, Cancel);
        using HttpResponseMessage signOut = await client.PostAsync(SignOutPath, null, Cancel);

        await AssertProblemAsync(update, HttpStatusCode.BadRequest, "antiforgery_rejected");
        await AssertProblemAsync(signOut, HttpStatusCode.BadRequest, "antiforgery_rejected");
        Assert.Equal(s.Data.A.Address, (await s.Data.StoredCaseAsync(s.Data.A)).ManualAddress);
        Assert.Equal("Active", Assert.Single(await s.SessionsAsync()).SessionState);
    }

    [Fact]
    public async Task CsrfTokenOfAnotherSession_IsRejected()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        CookieContainer cookies = new();
        using HttpClient victim = await s.SignInCompletelyAsync(cookies);
        using HttpClient attacker = await s.Host.SignedInAsync(
            s.Data.B.Broker.AccountId, s.Data.B.Broker.MembershipId, s.Data.B.Broker.OrganizationId);
        victim.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        victim.DefaultRequestHeaders.Add("X-CSRF-TOKEN", attacker.DefaultRequestHeaders.GetValues("X-CSRF-TOKEN"));

        using HttpResponseMessage response = await victim.PutAsJsonAsync(
            $"{Cases}/{s.Data.A.CaseId}/accident-facts", new { manualAddress = "Synthetic forged address" }, Cancel);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery_rejected");
        Assert.Equal(s.Data.A.Address, (await s.Data.StoredCaseAsync(s.Data.A)).ManualAddress);
    }

    [Fact]
    public async Task PasswordCodeAndSessionSecret_AreStoredOnlyAsDigests_AndNeverLogged()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        CookieContainer cookies = new();
        using HttpClient browser = await s.BrowserAsync(cookies);
        using HttpResponseMessage wrong = await s.SignInAsync(browser, password: "Synthetic-wrong-password");
        using HttpResponseMessage started = await s.SignInAsync(browser);
        string challengeCookie = cookies.GetCookies(s.Host.Address)["__Host-ic_signin"]!.Value;
        string code = s.Host.Codes.Latest;
        using HttpResponseMessage completed = await SendCodeAsync(browser, code);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        string sessionCookie = cookies.GetCookies(s.Host.Address)[SessionCookie.Name]!.Value;

        StaffCredential credential = await s.CredentialAsync();
        AuthenticationChallenge challenge = Assert.Single(await s.ChallengesAsync());
        ReferenceSession session = Assert.Single(await s.SessionsAsync());
        Assert.DoesNotContain(s.Password, credential.PasswordVerifier, StringComparison.Ordinal);
        Assert.Equal(32, challenge.OtpVerifier!.Length);
        Assert.NotEqual(SHA256.HashData(Encoding.ASCII.GetBytes(code)), challenge.OtpVerifier);
        Assert.Equal(32, session.ReferenceVerifier.Length);

        string logs = s.Host.Logs.All;
        Assert.NotEmpty(logs);
        Assert.DoesNotContain(s.Password, logs, StringComparison.Ordinal);
        Assert.DoesNotContain("Synthetic-wrong-password", logs, StringComparison.Ordinal);
        Assert.DoesNotContain(s.Login, logs, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(challengeCookie, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(sessionCookie, logs, StringComparison.Ordinal);
        // On its own, not as part of a longer number or identifier.
        Assert.DoesNotMatch($"(?<![0-9A-Za-z-]){Regex.Escape(code)}(?![0-9A-Za-z-])", logs);
    }

    [Fact]
    public async Task Database_RefusesFiveFailuresWithoutALock()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Account account = await work.AddAccountAsync();
        work.Iam.Add(NewCredential(account.AccountId, $"{Guid.NewGuid():N}@example.invalid", "synthetic-hash", failures: 5));

        await AssertRejectedByAsync(work.Iam, "CK_Iam_StaffCredential_Lockout");
    }

    [Fact]
    public async Task Database_RefusesASecondActiveCodeForOneAccount()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Account account = await work.AddAccountAsync();
        for (int generation = 1; generation <= 2; generation++)
        {
            work.Iam.Add(new AuthenticationChallenge
            {
                ChallengeId = Guid.NewGuid(),
                AccountId = account.AccountId,
                PurposeCode = "StaffSignIn",
                ContextBinding = RandomNumberGenerator.GetBytes(32),
                ChallengeGeneration = generation,
                IssuedAt = Now,
                ExpiresAt = Now.AddMinutes(5),
                ChallengeState = "Active",
            });
        }

        await AssertRejectedByAsync(work.Iam, "UX_Iam_AuthenticationChallenge_OneActive");
    }

    [Fact]
    public async Task OutsideTheMfaScope_ThePasswordSignsIn_UntilARightRequiresTheCode()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema, administrator: false);
        CookieContainer cookies = new();
        using HttpClient client = await scenario.BrowserAsync(cookies);

        using HttpResponseMessage signedIn = await scenario.SignInAsync(client);
        using HttpResponseMessage cases = await client.GetAsync("/api/cases", Cancel);

        Assert.Equal(HttpStatusCode.NoContent, signedIn.StatusCode);
        AssertProtectedCookie(signedIn, "__host-ic_session=");
        Assert.Equal(HttpStatusCode.OK, cases.StatusCode);
        Assert.Equal(0, scenario.Host.Codes.Count);
        Assert.Empty(await scenario.ChallengesAsync());
        Assert.Equal("Password", Assert.Single(await scenario.SessionsAsync()).AuthLevel);

        await scenario.Data.GrantRoleAsync(scenario.Data.A.Broker, RoleTypes.BrokerageAdmin);
        using HttpResponseMessage promoted = await client.GetAsync("/api/cases", Cancel);

        await AssertProblemAsync(promoted, HttpStatusCode.Forbidden, "mfa_required");
    }

    [Fact]
    public async Task OutsideTheMfaScope_AWrongPasswordStillSignsNobodyIn()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema, administrator: false);
        using HttpClient client = await scenario.BrowserAsync();

        using HttpResponseMessage response = await scenario.SignInAsync(client, password: scenario.Password + "x");

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "invalid_credentials");
        Assert.Empty(await scenario.SessionsAsync());
    }

    [Fact]
    public async Task ASensitivePermission_MakesTheCodeRequired()
    {
        await using Scenario scenario = await Scenario.StartAsync(schema, administrator: false);
        await scenario.Data.GrantRoleAsync(
            scenario.Data.A.Broker,
            RoleTypes.Broker,
            new TenantOperation("Synthetic.RecordPayment", "Case", RoleTypes.Broker));
        using HttpClient client = await scenario.BrowserAsync();

        using HttpResponseMessage response = await scenario.SignInAsync(client);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(1, scenario.Host.Codes.Count);
        Assert.Empty(await scenario.SessionsAsync());
    }

    [Fact]
    public async Task SigningInAndOut_AreAudited_WithTheTenantAndTheActor()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        CookieContainer cookies = new();
        using HttpClient client = await s.SignInCompletelyAsync(cookies);
        Guid sessionId = Assert.Single(await s.SessionsAsync()).SessionId;

        using HttpResponseMessage signedOut = await client.PostAsync(SignOutPath, null, Cancel);

        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);
        List<AuditEnvelope> audit = await s.Data.AuditAsync(s.Data.A);
        Assert.Equal(["Session.SignIn", "Session.SignOut"], audit.Select(x => x.ActionCode));
        Assert.Equal(["Mfa", "SignOut"], audit.Select(x => x.OutcomeCode));
        Assert.All(audit, x =>
        {
            Assert.Equal("A", x.EvidenceClass);
            Assert.Equal(s.Data.A.Broker.TenantId, x.OwnerTenantId);
            Assert.Equal(s.Data.A.Broker.OrganizationId, x.ActingOrganizationId);
            Assert.Equal(sessionId, x.ResourceId);
            Assert.NotEmpty(x.CorrelationId);
        });
    }

    [Fact]
    public async Task RefusedPasswordsAndCodes_AreAudited_AndFoundByTheTraceIdOfTheAnswer()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();

        using HttpResponseMessage wrong = await s.SignInAsync(browser, password: "Synthetic-wrong-password");
        using HttpResponseMessage unknown = await s.SignInAsync(browser, login: "synthetic-nobody@example.invalid");
        using HttpResponseMessage started = await s.SignInAsync(browser);
        using HttpResponseMessage badCode = await SendCodeAsync(browser, Different(s.Host.Codes.Latest));

        List<AuditEnvelope> audit = await s.Data.AuditAsync(s.Data.A);
        Assert.Equal(["WrongPassword", "CodeRejected"], audit.Select(x => x.OutcomeCode));
        Assert.All(audit, x => Assert.Equal("C", x.EvidenceClass));
        Assert.Equal(await TraceIdAsync(wrong), audit[0].CorrelationId);
        Assert.Equal(await TraceIdAsync(badCode), audit[1].CorrelationId);

        // An unknown login has no account to name, and what was typed is not kept.
        string trace = await TraceIdAsync(unknown);
        await using AudDbContext store = AudDbContext.Create(schema.RequireConnectionString());
        AuditEnvelope anonymous = await store.AuditEnvelopes.IgnoreQueryFilters()
            .SingleAsync(x => x.CorrelationId == trace, Cancel);
        Assert.Null(anonymous.ActorAccountId);
        Assert.Equal("AnonymousCaller", anonymous.ServiceActor);
        Assert.Equal("UnknownCredential", anonymous.OutcomeCode);
    }

    [Fact]
    public async Task NoAuditRecord_HoldsAPasswordCodeLoginOrToken()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        CookieContainer cookies = new();
        using HttpClient browser = await s.BrowserAsync(cookies);
        using HttpResponseMessage wrong = await s.SignInAsync(browser, password: "Synthetic-wrong-password");
        using HttpResponseMessage started = await s.SignInAsync(browser);
        string challengeCookie = cookies.GetCookies(s.Host.Address)["__Host-ic_signin"]!.Value;
        string code = s.Host.Codes.Latest;
        using HttpResponseMessage completed = await SendCodeAsync(browser, code);
        string sessionCookie = cookies.GetCookies(s.Host.Address)[SessionCookie.Name]!.Value;
        await ApiTestHost.AddCsrfTokenAsync(browser);
        string csrf = browser.DefaultRequestHeaders.GetValues("X-CSRF-TOKEN").Single();
        using HttpResponseMessage signedOut = await browser.PostAsync(SignOutPath, null, Cancel);
        byte[] verifier = Assert.Single(await s.SessionsAsync()).ReferenceVerifier;

        List<AuditEnvelope> audit = await s.Data.AuditAsync(s.Data.A);
        string stored = JsonSerializer.Serialize(audit);

        Assert.Equal(3, audit.Count);
        foreach (string secret in new[]
        {
            s.Password, "Synthetic-wrong-password", s.Login, challengeCookie, sessionCookie, csrf,
            Convert.ToHexString(verifier), Convert.ToBase64String(verifier),
        })
        {
            Assert.DoesNotContain(secret, stored, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotMatch($"(?<![0-9A-Za-z-]){Regex.Escape(code)}(?![0-9A-Za-z-])", stored);
    }

    private static async Task<string> TraceIdAsync(HttpResponseMessage response) =>
        (await ReadBodyAsync(response)).GetProperty("traceId").GetString()!;

    internal static StaffCredential NewCredential(Guid accountId, string login, string verifier, int failures = 0) => new()
    {
        StaffCredentialId = Guid.NewGuid(),
        AccountId = accountId,
        LoginIdentifierKey = login,
        CredentialState = "Active",
        PasswordVerifier = verifier,
        FactorVersion = 1,
        FailedSignInCount = failures,
        ChangedAt = Now,
    };

    private static Task<HttpResponseMessage> SendCodeAsync(HttpClient client, string code) =>
        client.PostAsJsonAsync(OtpPath, new { code }, Cancel);

    private static string Different(string code) => ((int.Parse(code) + 1) % 1_000_000).ToString("D6");

    private static void AssertProtectedCookie(HttpResponseMessage response, string prefix)
    {
        string cookie = response.Headers.GetValues("Set-Cookie")
            .Select(value => value.ToLowerInvariant())
            .Single(value => value.StartsWith(prefix, StringComparison.Ordinal));
        Assert.Contains("; secure", cookie, StringComparison.Ordinal);
        Assert.Contains("; httponly", cookie, StringComparison.Ordinal);
        Assert.Contains("; samesite=strict", cookie, StringComparison.Ordinal);
        Assert.Contains("; path=/", cookie, StringComparison.Ordinal);
    }

    /// <summary>
    /// Two committed tenants, the member of tenant A able to sign in, and a running API. Unless a test
    /// asks otherwise that member is also an administrator, so signing in needs the SMS code.
    /// </summary>
    private sealed class Scenario : IAsyncDisposable
    {
        private readonly string connectionString;

        private Scenario(string connectionString, TwoTenants data, ApiTestHost host)
        {
            this.connectionString = connectionString;
            Data = data;
            Host = host;
        }

        internal TwoTenants Data { get; }

        internal ApiTestHost Host { get; }

        internal string Login { get; } = $"synthetic-{Guid.NewGuid():N}@example.invalid";

        /// <summary>Generated for each run; no password is written in the repository.</summary>
        internal string Password { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));

        internal static async Task<Scenario> StartAsync(
            SqlSchemaFixture schema, bool administrator = true, Func<TwoTenants, ApiTestHost.Settings>? settings = null)
        {
            string connectionString = schema.RequireConnectionString();
            TwoTenants data = await TwoTenants.SeedAsync(connectionString);
            try
            {
                if (administrator)
                {
                    await data.GrantRoleAsync(data.A.Broker, RoleTypes.BrokerageAdmin);
                }

                ApiTestHost host = settings is null
                    ? await ApiTestHost.StartAsync(connectionString)
                    : await ApiTestHost.StartAsync(settings(data));
                try
                {
                    Scenario scenario = new(connectionString, data, host);
                    await scenario.AddStaffCredentialsAsync();
                    return scenario;
                }
                catch
                {
                    await host.DisposeAsync();
                    throw;
                }
            }
            catch
            {
                await data.DisposeAsync();
                throw;
            }
        }

        /// <summary>An anonymous browser that already holds its antiforgery token.</summary>
        internal async Task<HttpClient> BrowserAsync(CookieContainer? cookies = null)
        {
            HttpClient client = Host.Anonymous(cookies);
            await ApiTestHost.AddCsrfTokenAsync(client);
            return client;
        }

        internal Task<HttpResponseMessage> SignInAsync(
            HttpClient client, string? login = null, string? password = null, Guid? membershipId = null, string? captcha = null) =>
            client.PostAsJsonAsync(
                SignInPath,
                new
                {
                    loginIdentifier = login ?? Login,
                    password = password ?? Password,
                    captchaResponse = captcha ?? ApiTestHost.SyntheticCaptcha,
                    membershipId,
                },
                Cancel);

        /// <summary>Password, then code, then the antiforgery token of the new session.</summary>
        internal async Task<HttpClient> SignInCompletelyAsync(CookieContainer cookies)
        {
            HttpClient client = await BrowserAsync(cookies);
            using HttpResponseMessage started = await SignInAsync(client);
            Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
            using HttpResponseMessage completed = await SendCodeAsync(client, Host.Codes.Latest);
            Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
            await ApiTestHost.AddCsrfTokenAsync(client);
            return client;
        }

        internal Task<HttpClient> SignedInAsync() => Host.SignedInAsync(
            Data.A.Broker.AccountId, Data.A.Broker.MembershipId, Data.A.Broker.OrganizationId);

        internal async Task<StaffCredential> CredentialAsync()
        {
            await using IamDbContext iam = IamDbContext.Create(connectionString);
            return await iam.StaffCredentials.AsNoTracking()
                .SingleAsync(x => x.AccountId == Data.A.Broker.AccountId, Cancel);
        }

        internal async Task<List<ReferenceSession>> SessionsAsync()
        {
            await using IamDbContext iam = IamDbContext.Create(connectionString);
            return await iam.ReferenceSessions.AsNoTracking()
                .Where(x => x.AccountId == Data.A.Broker.AccountId).ToListAsync(Cancel);
        }

        internal async Task<List<AuthenticationChallenge>> ChallengesAsync()
        {
            await using IamDbContext iam = IamDbContext.Create(connectionString);
            return await iam.AuthenticationChallenges.AsNoTracking()
                .Where(x => x.AccountId == Data.A.Broker.AccountId).ToListAsync(Cancel);
        }

        public async ValueTask DisposeAsync()
        {
            await Host.DisposeAsync();
            await Data.DisposeAsync();
        }

        private async Task AddStaffCredentialsAsync()
        {
            await using IamDbContext iam = IamDbContext.Create(connectionString);
            iam.Add(NewCredential(Data.A.Broker.AccountId, Login, new Passwords().Hash(Password)));
            iam.Add(new PhoneCredential
            {
                PhoneCredentialId = Guid.NewGuid(),
                AccountId = Data.A.Broker.AccountId,
                ProtectedPhone = RandomNumberGenerator.GetBytes(48),
                NormalizedPhoneKey = RandomNumberGenerator.GetBytes(32),
                BindingState = "Current",
                VerifiedAt = Now,
                ValidFrom = Now,
            });
            await iam.SaveChangesAsync(Cancel);
        }
    }
}
