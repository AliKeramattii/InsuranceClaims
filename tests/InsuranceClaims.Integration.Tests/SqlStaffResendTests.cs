using System.Net;
using System.Text.Json;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Iam.Api;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Another code without the password (ADR-260): every limit, and what each refusal tells the caller.</summary>
public sealed partial class SqlAuthenticationTests
{
    private const string ResendPath = "/api/auth/staff/resend";
    private static readonly TimeSpan OverAMinute = TimeSpan.FromSeconds(61);

    [Fact]
    public async Task Resend_ReplacesTheCode_ShowsTheMaskedPhone_AndIsAudited()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        await GiveReadablePhoneAsync(s, "+989120004567");
        CookieContainer cookies = new();
        using HttpClient browser = await s.BrowserAsync(cookies);
        using HttpResponseMessage started = await s.SignInAsync(browser);
        await AssertCodeSentAsync(started, "0912***4567");
        string oldCode = s.Host.Codes.Latest;
        string oldChallenge = ChallengeOf(s, cookies);

        s.Host.Clock.Advance(OverAMinute);
        using HttpResponseMessage resent = await ResendAsync(browser);
        await AssertCodeSentAsync(resent, "0912***4567");
        AssertProtectedCookie(resent, "__host-ic_signin=");
        Assert.True(resent.Headers.CacheControl?.NoStore);
        Assert.Equal(2, s.Host.Codes.Count);
        string code = s.Host.Codes.Latest;

        CookieContainer copied = new();
        using HttpClient holder = await s.BrowserAsync(copied);
        copied.Add(s.Host.Address, new Cookie(AuthEndpoints.ChallengeCookie, oldChallenge, "/") { Secure = true });
        using HttpResponseMessage replaced = await SendCodeAsync(holder, oldCode);
        using HttpResponseMessage resentAgain = await ResendAsync(holder);
        using HttpResponseMessage completed = await SendCodeAsync(browser, code);

        await AssertProblemAsync(replaced, HttpStatusCode.Unauthorized, "otp_rejected");
        await AssertProblemAsync(resentAgain, HttpStatusCode.Unauthorized, "password_required");
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        Assert.Single(await s.SessionsAsync());
        List<AuditEnvelope> audit = await s.Data.AuditAsync(s.Data.A);
        AuditEnvelope record = Assert.Single(audit, x => x.ActionCode == "Session.ResendCode" && x.EvidenceClass == "A");
        Assert.Equal("Replaced", record.OutcomeCode);
        foreach (string written in new[] { JsonSerializer.Serialize(audit), s.Host.Logs.All })
        {
            Assert.DoesNotContain("0912***4567", written, StringComparison.Ordinal);
            Assert.DoesNotContain("9120004567", written, StringComparison.Ordinal);
            Assert.DoesNotContain(ChallengeOf(s, cookies, oldChallenge), written, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ResendWithinSixtySeconds_SaysHowLongToWait_AndTheFirstCodeStillWorks()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await s.SignInAsync(browser);
        s.Host.Clock.Advance(TimeSpan.FromSeconds(20));

        using HttpResponseMessage early = await ResendAsync(browser);
        using HttpResponseMessage earlyPassword = await s.SignInAsync(browser);
        using HttpResponseMessage completed = await SendCodeAsync(browser, s.Host.Codes.Latest);

        foreach (HttpResponseMessage refused in new[] { early, earlyPassword })
        {
            await AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "otp_requested_too_soon");
            Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds, 1, 40);
        }

        Assert.Equal(1, s.Host.Codes.Count);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
    }

    [Fact]
    public async Task AfterThreeCodesInTenMinutes_OnlyThePasswordSendsAnother()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage first = await s.SignInAsync(browser);
        s.Host.Clock.Advance(OverAMinute);
        using HttpResponseMessage second = await ResendAsync(browser);
        s.Host.Clock.Advance(OverAMinute);
        using HttpResponseMessage third = await ResendAsync(browser);
        Assert.True((await ReadBodyAsync(second)).TryGetProperty("resendAt", out _));
        Assert.Equal(HttpStatusCode.Accepted, third.StatusCode);
        // The answer already says that there is no fourth.
        Assert.False((await ReadBodyAsync(third)).TryGetProperty("resendAt", out _));

        s.Host.Clock.Advance(OverAMinute);
        using HttpResponseMessage fourth = await ResendAsync(browser);
        await AssertProblemAsync(fourth, HttpStatusCode.Unauthorized, "password_required");
        Assert.Null(fourth.Headers.RetryAfter);
        Assert.Equal(3, s.Host.Codes.Count);

        using HttpResponseMessage password = await s.SignInAsync(browser);
        Assert.Equal(HttpStatusCode.Accepted, password.StatusCode);
        Assert.Equal(4, s.Host.Codes.Count);
        s.Host.Clock.Advance(OverAMinute);
        // The password does not empty the window either.
        using HttpResponseMessage afterPassword = await ResendAsync(browser);
        await AssertProblemAsync(afterPassword, HttpStatusCode.Unauthorized, "password_required");
        using HttpResponseMessage completed = await SendCodeAsync(browser, s.Host.Codes.Latest);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
    }

    /// <summary>Slow requests stay below three in ten minutes, but one password does not last for ever.</summary>
    [Fact]
    public async Task TenMinutesAfterThePassword_NoFurtherCodeIsSent()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage first = await s.SignInAsync(browser);
        for (int code = 0; code < 2; code++)
        {
            s.Host.Clock.Advance(TimeSpan.FromSeconds(290));
            using HttpResponseMessage resent = await ResendAsync(browser);
            Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);
        }

        s.Host.Clock.Advance(TimeSpan.FromSeconds(280));
        using HttpResponseMessage late = await ResendAsync(browser);

        await AssertProblemAsync(late, HttpStatusCode.Unauthorized, "password_required");
        Assert.Equal(3, s.Host.Codes.Count);
    }

    [Fact]
    public async Task Resend_KeepsTheCountOfWrongCodes_AndTheLockSaysNoTime()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await s.SignInAsync(browser);
        await RejectAsync(s.Host.Codes.Latest, 3);
        s.Host.Clock.Advance(OverAMinute);
        using HttpResponseMessage resent = await ResendAsync(browser);
        Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);
        string code = s.Host.Codes.Latest;
        await RejectAsync(code, 2);

        using HttpResponseMessage right = await SendCodeAsync(browser, code);
        s.Host.Clock.Advance(OverAMinute);
        using HttpResponseMessage locked = await ResendAsync(browser);

        await AssertProblemAsync(right, HttpStatusCode.Unauthorized, "otp_rejected");
        await AssertProblemAsync(locked, HttpStatusCode.TooManyRequests, "otp_temporarily_locked");
        Assert.Null(locked.Headers.RetryAfter);
        Assert.Equal(2, s.Host.Codes.Count);
        Assert.Empty(await s.SessionsAsync());

        async Task RejectAsync(string correct, int count)
        {
            for (int attempt = 0; attempt < count; attempt++)
            {
                using HttpResponseMessage wrong = await SendCodeAsync(browser, Different(correct));
                await AssertProblemAsync(wrong, HttpStatusCode.Unauthorized, "otp_rejected");
            }
        }
    }

    /// <summary>The caller cannot tell what changed, nor that anything did: a stranger gets the same answer.</summary>
    [Theory]
    [InlineData("UPDATE dbo.Iam_Account SET AccountStatus = 'Suspended' WHERE AccountId = @id;")]
    [InlineData("UPDATE dbo.Iam_StaffCredential SET CredentialState = 'Suspended' WHERE AccountId = @id;")]
    [InlineData("UPDATE dbo.Iam_StaffCredential SET ChangedAt = DATEADD(second, 30, TODATETIMEOFFSET(SYSUTCDATETIME(), 0)) WHERE AccountId = @id;")]
    [InlineData("UPDATE dbo.Iam_StaffCredential SET TemporaryPasswordExpiresAt = DATEADD(hour, 1, TODATETIMEOFFSET(SYSUTCDATETIME(), 0)) WHERE AccountId = @id;")]
    [InlineData("UPDATE dbo.Iam_PhoneCredential SET VerifiedAt = NULL WHERE AccountId = @id;")]
    [InlineData("UPDATE dbo.Org_Membership SET MembershipState = 'Suspended' WHERE AccountId = @id;")]
    [InlineData("UPDATE dbo.Iam_AuthenticationChallenge SET ChallengeState = 'Revoked' WHERE AccountId = @id;")]
    public async Task ResendChecksTheAccountAgain_AndNeverSaysWhatChanged(string change)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await s.SignInAsync(browser);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        await s.Data.ExecuteAsync(change, s.Data.A.Broker.AccountId);
        s.Host.Clock.Advance(OverAMinute);
        using HttpClient stranger = await s.BrowserAsync();

        using HttpResponseMessage refused = await ResendAsync(browser);
        using HttpResponseMessage unknown = await ResendAsync(stranger);

        await AssertProblemAsync(refused, HttpStatusCode.Unauthorized, "password_required");
        await AssertSameRefusalAsync(unknown, refused);
        Assert.Equal(1, s.Host.Codes.Count);
        Assert.Contains(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Session.ResendCode" && x.EvidenceClass == "C");
    }

    [Fact]
    public async Task AChangedOrUsedChallenge_GetsTheAnswerOfAStranger()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        CookieContainer cookies = new();
        using HttpClient browser = await s.BrowserAsync(cookies);
        using HttpResponseMessage started = await s.SignInAsync(browser);
        string[] parts = ChallengeOf(s, cookies).Split('.');
        Assert.Equal(4, parts.Length);
        s.Host.Clock.Advance(OverAMinute);
        using HttpClient stranger = await s.BrowserAsync();
        using HttpResponseMessage unknown = await ResendAsync(stranger);

        // A later time for the password, another membership, another challenge, and no time at all.
        foreach (string forged in new[]
        {
            string.Join('.', parts[0], parts[1], parts[2], (long.Parse(parts[3]) + TimeSpan.TicksPerHour).ToString()),
            string.Join('.', parts[0], Guid.NewGuid().ToString("N"), parts[2], parts[3]),
            string.Join('.', Guid.NewGuid().ToString("N"), parts[1], parts[2], parts[3]),
            string.Join('.', parts[0], parts[1], parts[2]),
        })
        {
            CookieContainer jar = new();
            using HttpClient forger = await s.BrowserAsync(jar);
            jar.Add(s.Host.Address, new Cookie(AuthEndpoints.ChallengeCookie, forged, "/") { Secure = true });
            using HttpResponseMessage refused = await ResendAsync(forger);
            await AssertSameRefusalAsync(unknown, refused);
        }

        using HttpResponseMessage completed = await SendCodeAsync(browser, s.Host.Codes.Latest);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        CookieContainer copied = new();
        using HttpClient replay = await s.BrowserAsync(copied);
        copied.Add(s.Host.Address, new Cookie(AuthEndpoints.ChallengeCookie, string.Join('.', parts), "/") { Secure = true });
        using HttpResponseMessage used = await ResendAsync(replay);
        await AssertSameRefusalAsync(unknown, used);
        Assert.Equal(1, s.Host.Codes.Count);
    }

    [Fact]
    public async Task TwoResendsAtOnce_SendOneCode()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        CookieContainer cookies = new();
        using HttpClient browser = await s.BrowserAsync(cookies);
        using HttpResponseMessage started = await s.SignInAsync(browser);
        CookieContainer copied = new();
        using HttpClient tab = await s.BrowserAsync(copied);
        copied.Add(s.Host.Address, new Cookie(AuthEndpoints.ChallengeCookie, ChallengeOf(s, cookies), "/") { Secure = true });
        s.Host.Clock.Advance(OverAMinute);

        HttpResponseMessage[] answers = await Task.WhenAll(ResendAsync(browser), ResendAsync(tab));

        Assert.Single(answers, x => x.StatusCode == HttpStatusCode.Accepted);
        Assert.Single(answers, x => x.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests);
        Assert.Equal(2, s.Host.Codes.Count);
        Assert.Single(await s.ChallengesAsync(), x => x.ChallengeState == "Active");
        Array.ForEach(answers, x => x.Dispose());
    }

    /// <summary>The session counts from the password: a new code does not carry it past a suspension of the organization.</summary>
    [Fact]
    public async Task ASecondCode_DoesNotRenewThePassword()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await s.SignInAsync(browser);
        // Suspended and active again after the password was given, before the second code was sent.
        await s.Data.ExecuteAsync(
            "UPDATE dbo.Org_Organization SET StateEffectiveAt = DATEADD(second, 30, TODATETIMEOFFSET(SYSUTCDATETIME(), 0)) WHERE OrganizationId = @id;",
            s.Data.A.Broker.OrganizationId);
        s.Host.Clock.Advance(OverAMinute);
        using HttpResponseMessage resent = await ResendAsync(browser);
        Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);

        using HttpResponseMessage completed = await SendCodeAsync(browser, s.Host.Codes.Latest);

        await AssertProblemAsync(completed, HttpStatusCode.Unauthorized, "otp_rejected");
        Assert.Empty(await s.SessionsAsync());
    }

    [Fact]
    public async Task ResendStaysInTheDomainOfItsBrokerage()
    {
        await using Scenario s = await StartStaffDomainsAsync();
        CookieContainer cookiesA = new();
        CookieContainer cookiesB = new();
        CookieContainer cookiesShared = new();
        using HttpClient a = await StaffBrowserAsync(s.Host, StaffDomainA, cookiesA);
        using HttpClient b = await StaffBrowserAsync(s.Host, StaffDomainB, cookiesB);
        using HttpClient shared = await StaffBrowserAsync(s.Host, StaffSharedHost, cookiesShared);
        using HttpResponseMessage started = await s.SignInAsync(a);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        CopyStaffCookie(s.Host, cookiesA, cookiesB, AuthEndpoints.ChallengeCookie);
        CopyStaffCookie(s.Host, cookiesA, cookiesShared, AuthEndpoints.ChallengeCookie);
        s.Host.Clock.Advance(OverAMinute);

        using HttpResponseMessage inB = await ResendAsync(b);
        using HttpResponseMessage onShared = await ResendAsync(shared);
        using HttpResponseMessage inA = await ResendAsync(a);
        using HttpResponseMessage completed = await SendCodeAsync(a, s.Host.Codes.Latest);

        await AssertProblemAsync(inB, HttpStatusCode.Unauthorized, "password_required");
        await AssertProblemAsync(onShared, HttpStatusCode.Unauthorized, "password_required");
        Assert.Equal(HttpStatusCode.Accepted, inA.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, completed.StatusCode);
        Assert.Equal(s.Data.A.Broker.TenantId, Assert.Single(await s.SessionsAsync()).StaffTenantId);
    }

    [Fact]
    public async Task FailedDeliveryOfASecondCode_Is503_AndLeavesNoUsableCode()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient browser = await s.BrowserAsync();
        using HttpResponseMessage started = await s.SignInAsync(browser);
        s.Host.Clock.Advance(OverAMinute);
        s.Host.Codes.Fails = true;

        using HttpResponseMessage failed = await ResendAsync(browser);

        await AssertProblemAsync(failed, HttpStatusCode.ServiceUnavailable, "authentication_unavailable");
        Assert.All(await s.ChallengesAsync(), x => Assert.Equal("Revoked", x.ChallengeState));
    }

    private static Task<HttpResponseMessage> ResendAsync(HttpClient client) => client.PostAsync(ResendPath, null, Cancel);

    private static string ChallengeOf(Scenario s, CookieContainer cookies, string? whenGone = null) =>
        cookies.GetCookies(s.Host.Address)[AuthEndpoints.ChallengeCookie]?.Value ?? whenGone!;

    private static async Task AssertCodeSentAsync(HttpResponseMessage response, string phone)
    {
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        JsonElement body = await ReadBodyAsync(response);
        Assert.Equal(["expiresAt", "resendAt", "maskedPhone"], body.EnumerateObject().Select(x => x.Name));
        Assert.Equal(phone, body.GetProperty("maskedPhone").GetString());
        Assert.Equal(TimeSpan.FromMinutes(4),
            body.GetProperty("expiresAt").GetDateTimeOffset() - body.GetProperty("resendAt").GetDateTimeOffset());
    }

    /// <summary>Equal in status, headers that could tell, and every field but the trace.</summary>
    private static async Task AssertSameRefusalAsync(HttpResponseMessage expected, HttpResponseMessage actual)
    {
        Assert.Equal(expected.StatusCode, actual.StatusCode);
        Assert.False(actual.Headers.Contains("Set-Cookie"));
        Assert.Null(actual.Headers.RetryAfter);
        Assert.Equal(await FieldsAsync(expected), await FieldsAsync(actual));

        static async Task<string[]> FieldsAsync(HttpResponseMessage response) =>
            [.. (await ReadBodyAsync(response)).EnumerateObject().Where(x => x.Name != "traceId").Select(x => $"{x.Name}={x.Value}")];
    }

    private async Task GiveReadablePhoneAsync(Scenario s, string number)
    {
        await using IamDbContext iam = IamDbContext.Create(schema.RequireConnectionString());
        PhoneCredential phone = await iam.PhoneCredentials.SingleAsync(x => x.AccountId == s.Data.A.Broker.AccountId, Cancel);
        phone.ProtectedPhone = s.Host.Services.GetRequiredService<PhoneProtector>().Protect(phone.PhoneCredentialId, number);
        await iam.SaveChangesAsync(Cancel);
    }
}
