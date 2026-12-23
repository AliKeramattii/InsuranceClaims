using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using InsuranceClaims.Modules.Iam;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class TenantDomainTests
{
    private const string DomainA = "broker-a.claims.example.test";
    private const string DomainB = "custom-b.example.test";
    private const string ProxyHost = "ingress.internal.test";
    private static readonly TenantDomainDestination TenantA = new(Guid.NewGuid(), Guid.NewGuid(), "Tenant A");
    private static readonly TenantDomainDestination TenantB = new(Guid.NewGuid(), Guid.NewGuid(), "Tenant B");
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("")]
    [InlineData("/insuranceclaims")]
    public Task BrowserLoadsFoundationWithoutSql(string mount) => RunBrowserAsync(mount, "IC_FE_SCREENSHOTS", "ui-foundation.mjs");

    [Theory]
    [InlineData("")]
    [InlineData("/insuranceclaims")]
    public Task BrowserExercisesAssessmentPresentationWithoutSql(string mount) =>
        RunBrowserAsync(mount, "IC_FE04_SCREENSHOTS", "ui-assessment.mjs");

    [Theory]
    [InlineData("")]
    [InlineData("/insuranceclaims")]
    public Task BrowserExercisesClaimReferralWithoutSql(string mount) =>
        RunBrowserAsync(mount, "IC_FE05_SCREENSHOTS", "ui-claims.mjs");

    [Theory]
    [InlineData("")]
    [InlineData("/insuranceclaims")]
    public Task BrowserExercisesFinanceWithoutSql(string mount) =>
        RunBrowserAsync(mount, "IC_FE06_SCREENSHOTS", "ui-claims.mjs");

    [Theory]
    [InlineData("")]
    [InlineData("/insuranceclaims")]
    public Task BrowserExercisesPortalWithoutSql(string mount) =>
        RunBrowserAsync(mount, "IC_FE07_SCREENSHOTS", "ui-portal.mjs");

    [Theory]
    [InlineData("")]
    [InlineData("/insuranceclaims")]
    public async Task SessionFixtureObtainsCsrfAtTheConfiguredMount(string mount)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            AllowTestSignIn = true,
            Configuration = new() { ["TenantRouting:PathBase"] = mount },
        });
        using HttpClient client = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), membershipId: null);
        Assert.True(client.DefaultRequestHeaders.Contains("X-CSRF-TOKEN"));
    }

    private static async Task RunBrowserAsync(string mount, string outputSetting, string script)
    {
        string? screenshots = Environment.GetEnvironmentVariable(outputSetting);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(screenshots), $"Set {outputSetting} to an absolute artifact directory.");
        await using ApiTestHost host = await HostAsync(prefix: mount, browserJourney: true);
        ProcessStartInfo start = new("node")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
        };
        foreach (string argument in new[] { Path.Combine(AppContext.BaseDirectory, "Browser", script),
            host.Address.GetLeftPart(UriPartial.Authority), host.CertificatePin, DomainA, mount, screenshots! })
        {
            start.ArgumentList.Add(argument);
        }

        start.ArgumentList.Add(outputSetting);
        host.Timeline?.Attach(start, mount);
        using Process browser = Process.Start(start) ?? throw new InvalidOperationException("Could not start Node.js.");
        try
        {
            Task<string> errors = browser.StandardError.ReadToEndAsync(Cancel);
            await browser.WaitForExitAsync(Cancel);
            Assert.True(browser.ExitCode == 0, await errors);
        }
        finally
        {
            if (!browser.HasExited)
            {
                browser.Kill(entireProcessTree: true);
                await browser.WaitForExitAsync(CancellationToken.None);
            }
        }
    }

    [Theory]
    [InlineData("BROKER-A.Claims.Example.TEST.", DomainA)]
    [InlineData("bücher.example.test", "xn--bcher-kva.example.test")]
    [InlineData("broken..example.test", null)]
    [InlineData("example.test..", null)]
    [InlineData("*.example.test", null)]
    [InlineData("example.test:443", null)]
    [InlineData("127.0.0.1", null)]
    public void NormalizesDnsNames(string input, string? expected) =>
        Assert.Equal(expected, TenantHostname.Normalize(input));

    [Theory]
    [InlineData(DomainA, "/brands/test-a.svg", "/brands/test-b.svg")]
    [InlineData(DomainB, "/brands/test-b.svg", "/brands/test-a.svg")]
    public async Task TrustedDomainsRenderOnlyTheirOwnPreLoginBrand(string domain, string logo, string otherLogo)
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: "127.0.0.1");
        using HttpClient client = host.Anonymous();
        using HttpResponseMessage answer = await ForwardAsync(client, domain, "/sign-in");
        string html = await answer.Content.ReadAsStringAsync(Cancel);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.True(answer.Headers.CacheControl?.NoStore);
        Assert.Contains(logo, html);
        Assert.DoesNotContain(otherLogo, html);
        using HttpResponseMessage ownAsset = await ForwardAsync(client, domain, logo);
        using HttpResponseMessage otherAsset = await ForwardAsync(client, domain, otherLogo);
        Assert.Equal(HttpStatusCode.OK, ownAsset.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherAsset.StatusCode);
    }

    [Theory]
    [InlineData("unknown.example.test", "/sign-in")]
    [InlineData(DomainA, "/b/test-b/sign-in")]
    public async Task InvalidDestinationCannotFallBackToABrand(string domain, string path)
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: "127.0.0.1");
        using HttpClient client = host.Anonymous();
        using HttpResponseMessage answer = await ForwardAsync(client, domain, path);
        await TenantApiGateTests.AssertProblemAsync(answer, HttpStatusCode.NotFound, "tenant_host_unavailable");
    }

    [Fact]
    public async Task SharedHostKeepsLegacyPathAndIgnoresUntrustedForwardedHeaders()
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: "192.0.2.1");
        using HttpClient client = host.Anonymous();
        using HttpRequestMessage request = new(HttpMethod.Get, "/b/test-a/sign-in");
        request.Headers.Add("X-Forwarded-Host", DomainB);
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Original-Host", DomainB);
        request.Headers.Add("Forwarded", $"host={DomainB};proto=https");
        using HttpResponseMessage answer = await client.SendAsync(request, Cancel);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        string html = await answer.Content.ReadAsStringAsync(Cancel);
        Assert.Contains("/brands/test-a.svg", html);
        Assert.DoesNotContain("/brands/test-b.svg", html);

        using HttpResponseMessage spoofedProxy = await ForwardAsync(client, DomainB, "/sign-in");
        await TenantApiGateTests.AssertProblemAsync(spoofedProxy, HttpStatusCode.BadRequest, "tenant_host_unavailable");
    }

    [Fact]
    public async Task DirectHttpsWithMatchingSniResolvesADedicatedDomain()
    {
        await using ApiTestHost host = await HostAsync();
        using HttpClient client = host.Anonymous();
        using HttpRequestMessage request = new(HttpMethod.Get, "/sign-in");
        request.Headers.Host = DomainA;
        request.Headers.Add("X-Forwarded-Host", DomainB);
        using HttpResponseMessage answer = await client.SendAsync(request, Cancel);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Contains("/brands/test-a.svg", await answer.Content.ReadAsStringAsync(Cancel));
    }

    [Fact]
    public async Task DedicatedHostClaimOverPlainHttpIsRejected()
    {
        await using ApiTestHost host = await HostAsync(plainHttp: true);
        using HttpClient client = host.Anonymous();
        using HttpRequestMessage request = new(HttpMethod.Get, "/sign-in");
        request.Headers.Host = DomainB;
        request.Headers.Add("X-Forwarded-Proto", "https");
        using HttpResponseMessage answer = await client.SendAsync(request, Cancel);
        await TenantApiGateTests.AssertProblemAsync(answer, HttpStatusCode.BadRequest, "tenant_host_unavailable");
    }

    [Theory]
    [InlineData(DomainB + ", " + DomainA, "https")]
    [InlineData(DomainA, "http")]
    [InlineData(null, "https")]
    public async Task TrustedProxyMustSupplyASingleHttpsAuthority(string? domain, string scheme)
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: "127.0.0.1");
        using HttpClient client = host.Anonymous();
        using HttpResponseMessage answer = await ForwardAsync(client, domain, "/sign-in", scheme);
        await TenantApiGateTests.AssertProblemAsync(answer, HttpStatusCode.BadRequest, "tenant_host_unavailable");
    }

    [Fact]
    public async Task ResolvedDomainDoesNotAuthorizePrivateEndpoints()
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: "127.0.0.1");
        using HttpClient client = host.Anonymous();
        using HttpResponseMessage answer = await ForwardAsync(client, DomainA, "/api/members");
        await TenantApiGateTests.AssertProblemAsync(answer, HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Theory]
    [InlineData("")]
    [InlineData("/insuranceclaims")]
    public async Task StaffSignInRequiresTheCsrfTokenOfTheResolvedDomain(string prefix)
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: "127.0.0.1", withProviders: true, prefix: prefix);
        using HttpClient client = host.Anonymous();
        client.DefaultRequestHeaders.Host = ProxyHost;
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", DomainA);
        await ApiTestHost.AddCsrfTokenAsync(client, prefix + "/api/auth/antiforgery");
        using HttpResponseMessage ownToken = await SignInAsync();
        await TenantApiGateTests.AssertProblemAsync(ownToken, HttpStatusCode.BadRequest, "captcha_rejected");

        client.DefaultRequestHeaders.Remove("X-Forwarded-Host");
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", DomainB);
        client.DefaultRequestHeaders.Add("X-Tenant-Id", TenantA.TenantId.ToString());
        using HttpResponseMessage otherToken = await SignInAsync();
        await TenantApiGateTests.AssertProblemAsync(otherToken, HttpStatusCode.BadRequest, "antiforgery_rejected");

        await ApiTestHost.AddCsrfTokenAsync(client, prefix + "/api/auth/antiforgery");
        using HttpResponseMessage correctToken = await SignInAsync();
        await TenantApiGateTests.AssertProblemAsync(correctToken, HttpStatusCode.BadRequest, "captcha_rejected");
        Assert.Equal(0, host.Codes.Count);

        Task<HttpResponseMessage> SignInAsync() => client.PostAsJsonAsync(prefix + "/api/auth/staff/sign-in",
            new { loginIdentifier = "synthetic", password = "synthetic", captchaResponse = "reject" }, Cancel);
    }

    [Fact]
    public async Task MountPrefixIsRequiredBeforeRoutingAndIsIncludedInApiLocations()
    {
        const string prefix = "/insuranceclaims";
        await using ApiTestHost host = await HostAsync(trustedProxy: "127.0.0.1", prefix: prefix);
        using HttpClient client = host.Anonymous();
        client.DefaultRequestHeaders.Add("X-Forwarded-Prefix", prefix);

        using HttpResponseMessage noPrefix = await ForwardAsync(client, DomainA, "/api/auth/antiforgery");
        await TenantApiGateTests.AssertProblemAsync(noPrefix, HttpStatusCode.NotFound, "deployment_path_unavailable");
        using HttpResponseMessage partialPrefix = await ForwardAsync(client, DomainA, prefix + "-other/api/auth/antiforgery");
        await TenantApiGateTests.AssertProblemAsync(partialPrefix, HttpStatusCode.NotFound, "deployment_path_unavailable");
        using HttpResponseMessage foreignPath = await ForwardAsync(client, DomainA, prefix + "/b/test-b/api/auth/antiforgery");
        await TenantApiGateTests.AssertProblemAsync(foreignPath, HttpStatusCode.NotFound, "tenant_host_unavailable");
        using HttpResponseMessage sharedPath = await ForwardAsync(client, "127.0.0.1", prefix + "/b/test-a/api/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, sharedPath.StatusCode);
        string cookie = Assert.Single(sharedPath.Headers.GetValues("Set-Cookie"), value => value.StartsWith("__Host-ic_csrf="));
        Assert.Contains("path=/;", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);

        using HttpResponseMessage created = await ForwardAsync(client, DomainA, prefix + "/api/synthetic/location");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(prefix + "/api/synthetic/resource", created.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task BehindATrustedProxy_EachClientHasItsOwnSignInAllowance()
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: "127.0.0.1", withProviders: true);
        using HttpClient client = await ProxiedAsync(host);

        await ExhaustAsync(client, _ => "198.51.100.7");
        await AssertLimitedAsync(client, "198.51.100.7");
        // The port some proxies append is not part of the client, and the mapped form is the same address.
        await AssertLimitedAsync(client, "198.51.100.7:50123");
        await AssertLimitedAsync(client, "::ffff:198.51.100.7");
        await AssertCountedAsync(client, "198.51.100.8");
    }

    /// <summary>The proxy appends the peer it saw. What the client wrote stands to the left of it.</summary>
    [Fact]
    public async Task BehindATrustedProxy_ASpoofedAddress_BuysNoFurtherAttempts_AndBlocksNobodyElse()
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: "127.0.0.1", withProviders: true);
        using HttpClient client = await ProxiedAsync(host);

        await ExhaustAsync(client, attempt => $"203.0.113.{attempt}, 198.51.100.7");
        await AssertLimitedAsync(client, "203.0.113.200, 198.51.100.7");
        // Nor does naming the trusted proxy itself hide the client behind it.
        await AssertLimitedAsync(client, "203.0.113.201, 198.51.100.7, 127.0.0.1");
        await AssertCountedAsync(client, "203.0.113.1");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("192.0.2.1")]
    public async Task WithoutATrustedPeer_ForwardedForIsIgnored(string? trustedProxy)
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: trustedProxy, withProviders: true);
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);

        await ExhaustAsync(client, attempt => $"203.0.113.{attempt}");
        await AssertLimitedAsync(client, "203.0.113.200");
    }

    [Fact]
    public async Task BehindATrustedProxy_WithoutForwardedFor_AllClientsShareOneAllowance()
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: "127.0.0.1", withProviders: true);
        using HttpClient client = await ProxiedAsync(host);

        await ExhaustAsync(client, _ => null);
        await AssertLimitedAsync(client, null);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("198.51.100.7, ")]
    [InlineData("1")]
    [InlineData("0x7f.0.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("fe80::1%3")]
    public async Task BehindATrustedProxy_AnAddressThatIsNone_IsRejected(string forwardedFor)
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: "127.0.0.1", withProviders: true);
        using HttpClient client = await ProxiedAsync(host);

        using HttpResponseMessage answer = await AttemptAsync(client, forwardedFor);

        await TenantApiGateTests.AssertProblemAsync(answer, HttpStatusCode.BadRequest, "tenant_host_unavailable");
    }

    [Theory]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff::9", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    [InlineData("198.51.100.7", "::ffff:198.51.100.7", true)]
    [InlineData("198.51.100.7", "198.51.100.8", false)]
    public void OneAllowance_CoversOneIpv4Address_OrOneIpv6Network(string first, string second, bool same) =>
        Assert.Equal(same, IamModule.ClientPartition(IPAddress.Parse(first)) == IamModule.ClientPartition(IPAddress.Parse(second)));

    private static async Task<HttpClient> ProxiedAsync(ApiTestHost host)
    {
        HttpClient client = host.Anonymous();
        client.DefaultRequestHeaders.Host = ProxyHost;
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", DomainA);
        await ApiTestHost.AddCsrfTokenAsync(client);
        return client;
    }

    private static async Task<HttpResponseMessage> AttemptAsync(HttpClient client, string? forwardedFor)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/api/auth/staff/sign-in")
        {
            Content = JsonContent.Create(new { loginIdentifier = "synthetic", password = "synthetic", captchaResponse = "reject" }),
        };
        if (forwardedFor is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
        }

        return await client.SendAsync(request, Cancel);
    }

    private static async Task ExhaustAsync(HttpClient client, Func<int, string?> forwardedFor)
    {
        for (int attempt = 1; attempt <= AuthenticationPolicy.RequestsPerMinutePerAddress; attempt++)
        {
            await AssertCountedAsync(client, forwardedFor(attempt));
        }
    }

    private static async Task AssertCountedAsync(HttpClient client, string? forwardedFor)
    {
        using HttpResponseMessage answer = await AttemptAsync(client, forwardedFor);
        await TenantApiGateTests.AssertProblemAsync(answer, HttpStatusCode.BadRequest, "captcha_rejected");
    }

    private static async Task AssertLimitedAsync(HttpClient client, string? forwardedFor)
    {
        using HttpResponseMessage answer = await AttemptAsync(client, forwardedFor);
        await TenantApiGateTests.AssertProblemAsync(answer, HttpStatusCode.TooManyRequests, "rate_limited");
    }

    private static async Task<HttpResponseMessage> ForwardAsync(
        HttpClient client, string? forwardedHost, string path, string scheme = "https")
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Host = ProxyHost;
        if (forwardedHost is not null)
        {
            request.Headers.Add("X-Forwarded-Host", forwardedHost);
        }

        request.Headers.Add("X-Forwarded-Proto", scheme);
        return await client.SendAsync(request, Cancel);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/insuranceclaims")]
    public async Task DedicatedHostServesItsPageAndAssetsUnderTheMount(string mount)
    {
        await using ApiTestHost host = await HostAsync(trustedProxy: "127.0.0.1", prefix: mount);
        using HttpClient client = host.Anonymous();

        using HttpResponseMessage page = await ForwardAsync(client, DomainA, mount + "/sign-in");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        string html = await page.Content.ReadAsStringAsync(Cancel);
        Assert.Contains($"<base href=\"{mount}/\" />", html);
        Assert.Contains($"href=\"{mount}/brands/test-a.svg\"", html);

        using HttpResponseMessage runtime = await ForwardAsync(client, DomainA, mount + "/_framework/dotnet.js");
        Assert.Equal(HttpStatusCode.OK, runtime.StatusCode);
        using HttpResponseMessage foreignLogo = await ForwardAsync(client, DomainA, mount + "/brands/test-b.svg");
        Assert.Equal(HttpStatusCode.NotFound, foreignLogo.StatusCode);
    }

    private static Task<ApiTestHost> HostAsync(
        string? trustedProxy = null, bool plainHttp = false, bool withProviders = false, string prefix = "", bool browserJourney = false)
    {
        Dictionary<string, string> configuration = new()
        {
            ["AllowedHosts"] = "*",
            ["TenantRouting:PathBase"] = prefix,
            ["Branding:Brokerages:test-a:OrganizationId"] = TenantA.OrganizationId.ToString(),
            ["Branding:Brokerages:test-a:ProductName"] = "کارگزاری آزمایشی الف",
            ["Branding:Brokerages:test-a:LogoPath"] = "/brands/test-a.svg",
            ["Branding:Brokerages:test-a:PrimaryColor"] = "#0B3D4A",
            ["Branding:Brokerages:test-a:AccentColor"] = "#5EEAD4",
            ["Branding:Brokerages:test-b:OrganizationId"] = TenantB.OrganizationId.ToString(),
            ["Branding:Brokerages:test-b:LogoPath"] = "/brands/test-b.svg",
        };
        if (trustedProxy is not null)
        {
            configuration["TenantRouting:ProxyHost"] = ProxyHost;
            configuration["TenantRouting:TrustedProxies:0"] = trustedProxy;
        }

        // A rejected CAPTCHA never opens this connection.
        string? connection = withProviders ? "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True" : null;
        return ApiTestHost.StartAsync(new ApiTestHost.Settings(connection)
        {
            ServeUi = true,
            BrowserJourney = browserJourney,
            PlainHttp = plainHttp,
            WithProviders = withProviders,
            UseSni = !plainHttp,
            Configuration = configuration,
            ConfigureServices = services => services.AddSingleton<ITenantDomainDirectory, TestDomains>(),
            ExtraEndpoints = app => app.MapGet("/api/synthetic/location",
                () => Results.Created("/api/synthetic/resource", new { })).AllowAnonymous(),
        });
    }

    private sealed class TestDomains : ITenantDomainDirectory
    {
        public Task<TenantDomainDestination?> ResolveOrganizationAsync(Guid organizationId, CancellationToken cancellationToken,
            bool includeSuspended = false) =>
            Task.FromResult(new[] { TenantA, TenantB }.SingleOrDefault(tenant => tenant.OrganizationId == organizationId));

        public Task<TenantDomainDestination?> ResolveAsync(string hostname, CancellationToken cancellationToken,
            bool includeSuspended = false) =>
            Task.FromResult(hostname switch
            {
                DomainA => TenantA,
                DomainB => TenantB,
                _ => null,
            });
    }
}
