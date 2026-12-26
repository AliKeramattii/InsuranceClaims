using System.Net;
using System.Net.Http.Json;
using InsuranceClaims.Modules.Iam.Api;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>CSRF, rate limiting, cookie settings and missing providers. No database server is needed.</summary>
public sealed class AuthenticationGateTests
{
    // Never opened. A request that tried to would fail with 500 instead of the expected refusal.
    private const string Offline = "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True";

    private const string SignIn = "/api/auth/staff/sign-in";
    private const string Otp = "/api/auth/staff/otp";
    private const string Resend = "/api/auth/staff/resend";
    private const string PersonalSignInPath = "/api/auth/personal/sign-in";
    private const string PersonalOtpPath = "/api/auth/personal/otp";
    private const string SyntheticMobile = "+12025550134";
    private const string PersonalScope = "/b/synthetic";
    private static readonly TenantRequestContext PersonalTenant = new(Guid.NewGuid(), Guid.NewGuid(), "Synthetic tenant");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(SignIn)]
    [InlineData(Otp)]
    [InlineData(Resend)]
    [InlineData(PersonalSignInPath)]
    [InlineData(PersonalOtpPath)]
    public async Task AnonymousChange_WithoutACsrfToken_Is400(string path)
    {
        await using ApiTestHost host = await OfflineHostAsync(withProviders: true);
        using HttpClient client = host.Anonymous();

        using HttpResponseMessage response = await client.PostAsJsonAsync(path, SyntheticSignIn(), Cancel);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery_rejected");
        Assert.Equal(0, host.Codes.Count);
    }

    [Fact]
    public async Task SignedInChange_WithoutACsrfToken_Is400()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient client = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            $"/api/cases/{Guid.NewGuid()}/accident-facts", new { manualAddress = "Synthetic address" }, Cancel);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery_rejected");
    }

    [Fact]
    public async Task CsrfTokenWithoutItsCookie_Is400()
    {
        await using ApiTestHost host = await OfflineHostAsync(withProviders: true);
        using HttpClient owner = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(owner);
        using HttpClient other = host.Anonymous();
        other.DefaultRequestHeaders.Add("X-CSRF-TOKEN", owner.DefaultRequestHeaders.GetValues("X-CSRF-TOKEN"));

        using HttpResponseMessage response = await other.PostAsJsonAsync(SignIn, SyntheticSignIn(), Cancel);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery_rejected");
    }

    [Theory]
    [InlineData("https://attacker.invalid")]
    [InlineData("null")]
    public async Task ChangeFromAnotherOrigin_Is400_EvenWithAValidToken(string origin)
    {
        await using ApiTestHost host = await OfflineHostAsync(withProviders: true);
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);
        client.DefaultRequestHeaders.Add("Origin", origin);

        using HttpResponseMessage response = await client.PostAsJsonAsync(SignIn, SyntheticSignIn(), Cancel);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery_rejected");
    }

    [Fact]
    public async Task WithoutConfiguredProviders_SignInIsRefusedClearly()
    {
        await using ApiTestHost host = await OfflineHostAsync(withProviders: false);
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);

        using HttpResponseMessage response = await client.PostAsJsonAsync(SignIn, SyntheticSignIn(), Cancel);

        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "authentication_unavailable");
        Assert.Contains("OTP delivery provider configured: False", host.Logs.All, StringComparison.Ordinal);
        Assert.Contains("CAPTCHA provider configured: True", host.Logs.All, StringComparison.Ordinal);
        Assert.DoesNotContain(SyntheticSignIn().Password, host.Logs.All, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(OtpCodes.KeySetting)]
    [InlineData(PhoneProtector.KeySetting)]
    public async Task PersonalOtp_WithoutRequiredProviderOrKey_FailsClosed(string? missingKey)
    {
        await using ApiTestHost host = await ScopedOfflineHostAsync(missingKey is not null,
            missingKey is null ? [] : new() { [missingKey] = "" });
        CookieContainer cookies = new();
        using HttpClient client = host.Anonymous(cookies);
        await ApiTestHost.AddCsrfTokenAsync(client, PersonalScope + "/api/auth/antiforgery");
        using HttpResponseMessage start = await client.PostAsJsonAsync(PersonalScope + PersonalSignInPath,
            new { mobile = SyntheticMobile }, Cancel);
        await AssertProblemAsync(start, HttpStatusCode.ServiceUnavailable, "authentication_unavailable");
        Assert.False(start.Headers.Contains("Set-Cookie"));

        cookies.Add(host.Address, new Cookie(AuthEndpoints.PersonalChallengeName(PersonalTenant),
            PendingChallenge.Create(Guid.Empty, DateTimeOffset.UtcNow).Serialize(), "/") { Secure = true });
        using HttpResponseMessage complete = await client.PostAsJsonAsync(PersonalScope + PersonalOtpPath,
            new { mobile = SyntheticMobile, code = "123456" }, Cancel);
        await AssertProblemAsync(complete, HttpStatusCode.ServiceUnavailable, "authentication_unavailable");
        Assert.False(complete.Headers.Contains("Set-Cookie"));
        Assert.Equal(0, host.Codes.Count);
    }

    [Fact]
    public async Task PersonalOtp_StaffChallengeCookieIsNotAccepted()
    {
        await using ApiTestHost host = await ScopedOfflineHostAsync(withProviders: true, []);
        CookieContainer cookies = new();
        using HttpClient client = host.Anonymous(cookies);
        await ApiTestHost.AddCsrfTokenAsync(client, PersonalScope + "/api/auth/antiforgery");
        cookies.Add(host.Address, new Cookie(AuthEndpoints.ChallengeCookie,
            PendingChallenge.Create(Guid.NewGuid(), DateTimeOffset.UtcNow).Serialize(), "/") { Secure = true });
        using HttpResponseMessage response = await client.PostAsJsonAsync(PersonalScope + PersonalOtpPath,
            new { mobile = SyntheticMobile, code = "123456" }, Cancel);
        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "otp_rejected");
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task PersonalOtp_RequiresAResolvedTenantAndATokenFromThatTenant()
    {
        await using ApiTestHost host = await ScopedOfflineHostAsync(withProviders: false, []);
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);
        client.DefaultRequestHeaders.Add("X-Tenant-Id", PersonalTenant.TenantId.ToString());
        using HttpResponseMessage unscoped = await client.PostAsJsonAsync(PersonalSignInPath,
            new { mobile = SyntheticMobile, tenantId = PersonalTenant.TenantId }, Cancel);
        await AssertProblemAsync(unscoped, HttpStatusCode.NotFound, "tenant_host_unavailable");
        using HttpResponseMessage wrongToken = await client.PostAsJsonAsync(PersonalScope + PersonalSignInPath,
            new { mobile = SyntheticMobile }, Cancel);
        await AssertProblemAsync(wrongToken, HttpStatusCode.BadRequest, "antiforgery_rejected");
        Assert.Equal(0, host.Codes.Count);
    }

    [Fact]
    public async Task RejectedCaptcha_StopsBeforeTheCredentialIsRead()
    {
        await using ApiTestHost host = await OfflineHostAsync(withProviders: true);
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            SignIn, SyntheticSignIn() with { CaptchaResponse = "synthetic-captcha-fail" }, Cancel);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "captcha_rejected");
    }

    [Theory]
    [InlineData(SignIn)]
    [InlineData(Otp)]
    [InlineData(Resend)]
    [InlineData(PersonalSignInPath)]
    [InlineData(PersonalOtpPath)]
    public async Task TooManyRequestsFromOneAddress_Are429(string path)
    {
        await using ApiTestHost host = await OfflineHostAsync(withProviders: false);
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);

        for (int attempt = 0; attempt < AuthenticationPolicy.RequestsPerMinutePerAddress; attempt++)
        {
            using HttpResponseMessage allowed = await client.PostAsJsonAsync(path, SyntheticSignIn(), Cancel);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        using HttpResponseMessage limited = await client.PostAsJsonAsync(path, SyntheticSignIn(), Cancel);

        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
    }

    [Fact]
    public async Task FreshActionSharesTheAddressBudgetWithSignIn_AndAnotherAddressHasItsOwnBudget()
    {
        await using ApiTestHost host = await OfflineHostAsync(withProviders: false);
        using HttpClient first = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(first);
        for (int attempt = 0; attempt < AuthenticationPolicy.RequestsPerMinutePerAddress; attempt++)
        {
            using HttpResponseMessage signIn = await first.PostAsJsonAsync(SignIn, SyntheticSignIn(), Cancel);
            await AssertProblemAsync(signIn, HttpStatusCode.ServiceUnavailable, "authentication_unavailable");
        }

        const string freshAction = "/api/auth/fresh-action";
        using HttpResponseMessage limited = await first.PostAsJsonAsync(freshAction, new { }, Cancel);
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Null(limited.Headers.RetryAfter);

        using HttpClient second = host.AnonymousFromLoopback(IPAddress.Parse("127.0.0.2"));
        using HttpResponseMessage challenged = await second.PostAsJsonAsync(freshAction, new { }, Cancel);
        await AssertProblemAsync(challenged, HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Fact]
    public async Task BrowserViewportJourneysNeedSeparateHostsForTheSameLoopbackAddress()
    {
        await using ApiTestHost desktop = await OfflineHostAsync(withProviders: true);
        await CompleteAuthenticationRequestsAsync(desktop);

        using HttpClient sameHostMobile = desktop.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(sameHostMobile);
        await SendSignInRequestsAsync(sameHostMobile);
        using HttpResponseMessage blockedOtp = await sameHostMobile.PostAsJsonAsync(Otp, new { code = "123456" }, Cancel);
        await AssertProblemAsync(blockedOtp, HttpStatusCode.TooManyRequests, "rate_limited");
        using HttpResponseMessage anonymousCases = await sameHostMobile.GetAsync("/api/cases", Cancel);
        await AssertProblemAsync(anonymousCases, HttpStatusCode.Unauthorized, "authentication_required");

        await using ApiTestHost mobile = await OfflineHostAsync(withProviders: true);
        await CompleteAuthenticationRequestsAsync(mobile);

        static async Task CompleteAuthenticationRequestsAsync(ApiTestHost host)
        {
            for (int membership = 0; membership < 2; membership++)
            {
                using HttpClient client = host.Anonymous();
                await ApiTestHost.AddCsrfTokenAsync(client);
                await SendSignInRequestsAsync(client);
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    using HttpResponseMessage otp = await client.PostAsJsonAsync(Otp, new { code = "123456" }, Cancel);
                    await AssertProblemAsync(otp, HttpStatusCode.Unauthorized, "otp_rejected");
                }

                host.Clock.Advance(TimeSpan.FromMinutes(2));
            }
        }

        static async Task SendSignInRequestsAsync(HttpClient client)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                using HttpResponseMessage signIn = await client.PostAsJsonAsync(
                    SignIn, SyntheticSignIn() with { CaptchaResponse = "synthetic-captcha-fail" }, Cancel);
                await AssertProblemAsync(signIn, HttpStatusCode.BadRequest, "captcha_rejected");
            }
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-challenge")]
    public async Task CodeWithoutAStartedSignIn_Is401(string? cookie)
    {
        await using ApiTestHost host = await OfflineHostAsync(withProviders: true);
        CookieContainer cookies = new();
        using HttpClient client = host.Anonymous(cookies);
        await ApiTestHost.AddCsrfTokenAsync(client);
        if (cookie is not null)
        {
            cookies.Add(host.Address, new Cookie("__Host-ic_signin", cookie, "/") { Secure = true });
        }

        using HttpResponseMessage response = await client.PostAsJsonAsync(Otp, new { code = "123456" }, Cancel);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "otp_rejected");
        Assert.False(response.Headers.Contains("Set-Cookie"));

        using HttpResponseMessage another = await client.PostAsync(Resend, null, Cancel);
        await AssertProblemAsync(another, HttpStatusCode.Unauthorized, "password_required");
        Assert.False(another.Headers.Contains("Set-Cookie"));
        Assert.Equal(0, host.Codes.Count);
    }

    [Theory]
    [InlineData("+989120004567", "0912***4567")]
    [InlineData("+12025550134", "***0134")]
    public void MaskedPhone_ShowsOnlyEnoughToRecognizeIt(string number, string shown) =>
        Assert.Equal(shown, PhoneNumbers.Mask(number));

    [Fact]
    public void TheTimeOfThePassword_IsPartOfTheBinding()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        PendingChallenge staff = PendingChallenge.Create(Guid.NewGuid(), now, now);
        PendingChallenge read = PendingChallenge.Parse(staff.Serialize())!;
        string later = staff.Serialize()[..^1] + (staff.Serialize()[^1] == '1' ? '2' : '1');

        Assert.Equal(now.UtcTicks, read.ProvedAt!.Value.UtcTicks);
        Assert.Equal(staff.Binding(), read.Binding());
        Assert.NotEqual(staff.Binding(), PendingChallenge.Parse(later)!.Binding());
        Assert.Null(PendingChallenge.Parse(PendingChallenge.Create(Guid.NewGuid(), now).Serialize())!.ProvedAt);
        foreach (string invalid in new[] { "x", "-1", long.MaxValue.ToString(), "" })
        {
            Assert.Null(PendingChallenge.Parse(staff.Serialize()[..(staff.Serialize().LastIndexOf('.') + 1)] + invalid));
        }
    }

    [Theory]
    [InlineData("/api/auth/sign-out")]
    [InlineData("/api/auth/sign-out-all")]
    public async Task SignOut_WithoutASession_Is401(string path)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient client = host.Anonymous();

        using HttpResponseMessage response = await client.PostAsync(path, null, Cancel);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Fact]
    public async Task SessionCookie_IsHttpOnlySecureAndSameSiteStrict()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();

        CookieAuthenticationOptions options = host.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(SessionCookie.Scheme);

        Assert.StartsWith("__Host-", options.Cookie.Name, StringComparison.Ordinal);
        Assert.True(options.Cookie.HttpOnly);
        Assert.Equal(CookieSecurePolicy.Always, options.Cookie.SecurePolicy);
        Assert.Equal(SameSiteMode.Strict, options.Cookie.SameSite);
        Assert.Equal("/", options.Cookie.Path);
        Assert.Null(options.Cookie.Domain);
    }

    [Fact]
    public async Task AntiforgeryCookie_IsHttpOnlySecureAndSameSiteStrict()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient client = host.Anonymous();

        using HttpResponseMessage response = await client.GetAsync("/api/auth/antiforgery", Cancel);

        string cookie = Assert.Single(response.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.StartsWith("__host-ic_csrf=", cookie, StringComparison.Ordinal);
        Assert.Contains("; secure", cookie, StringComparison.Ordinal);
        Assert.Contains("; httponly", cookie, StringComparison.Ordinal);
        Assert.Contains("; samesite=strict", cookie, StringComparison.Ordinal);
        Assert.Contains("; path=/", cookie, StringComparison.Ordinal);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Theory]
    [InlineData("GET", "/api/auth/antiforgery")]
    [InlineData("POST", SignIn)]
    [InlineData("POST", Otp)]
    [InlineData("POST", Resend)]
    [InlineData("POST", PersonalSignInPath)]
    [InlineData("POST", PersonalOtpPath)]
    [InlineData("POST", "/api/auth/sign-out")]
    [InlineData("POST", "/api/auth/sign-out-all")]
    public async Task OverPlainHttp_TheSignInEndpointsAreRefused(string method, string path)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline)
        {
            WithProviders = true,
            PlainHttp = true,
        });
        using HttpClient client = host.Anonymous();
        using HttpRequestMessage request = new(new HttpMethod(method), path);

        using HttpResponseMessage response = await client.SendAsync(request, Cancel);

        Assert.Equal("http", host.Address.Scheme);
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "https_required");
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task ByDefault_NoOtpDeliveryIsConfigured_AndTheCaptchaIsTheBuiltInOne()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();

        Assert.False(host.Services.GetRequiredService<IOtpDelivery>().IsConfigured);
        Assert.IsType<SumCaptcha>(host.Services.GetRequiredService<ICaptchaVerifier>());
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task DevelopmentOtpSink_OutsideDevelopment_StopsTheStartup(string environment)
    {
        InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline)
            {
                Environment = environment,
                UseDevelopmentOtpSink = true,
            }));

        Assert.Contains("Development", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DevelopmentOtpSink_IsUsedInDevelopmentOnlyWhenSwitchedOn()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline)
        {
            Environment = Environments.Development,
            UseDevelopmentOtpSink = true,
        });

        Assert.IsType<DevelopmentOtpSink>(host.Services.GetRequiredService<IOtpDelivery>());
        Assert.IsType<SumCaptcha>(host.Services.GetRequiredService<ICaptchaVerifier>());
    }

    [Fact]
    public async Task DevelopmentOtpSink_KeepsTheCodeInMemoryAndGivesItOnce()
    {
        DevelopmentOtpSink sink = new();
        Guid phone = Guid.NewGuid();

        await sink.DeliverAsync(new OtpDeliveryRequest(phone, new byte[] { 1 }, "012345", DateTimeOffset.UtcNow), Cancel);

        Assert.True(sink.TryTake(phone, out string? code));
        Assert.Equal("012345", code);
        Assert.False(sink.TryTake(phone, out _));
    }

    [Fact]
    public void Password_IsStoredOnlyAsASaltedHash()
    {
        Passwords passwords = new();
        const string Password = "Synthetic-password-1";

        string first = passwords.Hash(Password);
        string second = passwords.Hash(Password);

        Assert.NotEqual(first, second);
        Assert.DoesNotContain(Password, first, StringComparison.Ordinal);
        Assert.NotEqual(Microsoft.AspNetCore.Identity.PasswordVerificationResult.Failed, passwords.Verify(first, Password));
        Assert.Equal(Microsoft.AspNetCore.Identity.PasswordVerificationResult.Failed, passwords.Verify(first, Password + "x"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64")]
    [InlineData("c2hvcnQ=")]
    public void OtpKey_MissingOrTooShort_IsNotConfigured(string? key)
    {
        OtpCodes codes = new(new ConfigurationBuilder()
            .AddInMemoryCollection([new(OtpCodes.KeySetting, key)])
            .Build());

        Assert.False(codes.IsConfigured);
        Assert.Throws<InvalidOperationException>(() => codes.Verifier(Guid.NewGuid(), "123456"));
    }

    private static Task<ApiTestHost> OfflineHostAsync(bool withProviders) =>
        ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline) { WithProviders = withProviders });

    private static Task<ApiTestHost> ScopedOfflineHostAsync(bool withProviders, Dictionary<string, string> configuration)
    {
        configuration["Branding:Brokerages:synthetic:OrganizationId"] = PersonalTenant.OrganizationId.ToString();
        return ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline)
        {
            WithProviders = withProviders,
            Configuration = configuration,
            ConfigureServices = services => services.AddSingleton<ITenantDomainDirectory, SyntheticDomainDirectory>(),
        });
    }

    private sealed class SyntheticDomainDirectory : ITenantDomainDirectory
    {
        public Task<TenantDomainDestination?> ResolveAsync(string hostname, CancellationToken cancellationToken,
            bool includeSuspended = false) =>
            Task.FromResult<TenantDomainDestination?>(null);

        public Task<TenantDomainDestination?> ResolveOrganizationAsync(Guid organizationId, CancellationToken cancellationToken,
            bool includeSuspended = false) =>
            Task.FromResult<TenantDomainDestination?>(organizationId == PersonalTenant.OrganizationId
                ? new(PersonalTenant.TenantId, organizationId, PersonalTenant.DisplayName) : null);
    }

    private static SyntheticRequest SyntheticSignIn() =>
        new("synthetic.staff@example.invalid", "Synthetic-password-1", ApiTestHost.SyntheticCaptcha);

    private sealed record SyntheticRequest(string LoginIdentifier, string Password, string CaptchaResponse);
}
