using System.Net;
using System.Text.RegularExpressions;
using InsuranceClaims.Client.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The host serving the interface from its own origin (AC-T033-01, 02 and 06). No database server is
/// needed: nothing here has a session.
/// </summary>
public sealed class UiHostTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/")]
    [InlineData("/sign-in")]
    [InlineData("/cases")]
    [InlineData("/reports")]
    [InlineData("/settings")]
    [InlineData("/b/test-a/sign-in")]
    public async Task EveryRoute_ServesTheRightToLeftShell_WithoutAnyPageContent(string path)
    {
        await using ApiTestHost host = await HostAsync();
        using HttpClient browser = host.Anonymous();

        using HttpResponseMessage response = await browser.GetAsync(path, Cancel);
        string html = await response.Content.ReadAsStringAsync(Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<html lang=\"fa\" dir=\"rtl\">", html);
        Assert.Contains("webassembly", html);
        // Nothing is rendered on the server: pages appear in the browser, after the session is known.
        Assert.DoesNotContain("<h1", html);
    }

    [Theory]
    [InlineData("/sign-in")]
    [InlineData("/api/auth/session")]
    [InlineData("/app.css")]
    public async Task EveryAnswer_CarriesTheSecurityHeaders(string path)
    {
        await using ApiTestHost host = await HostAsync();
        using HttpClient browser = host.Anonymous();

        using HttpResponseMessage response = await browser.GetAsync(path, Cancel);

        string policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("default-src 'self'", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.Contains("object-src 'none'", policy);
        // Nothing may come from another origin, and no script may be written inline.
        Assert.DoesNotContain("http", policy);
        Assert.DoesNotContain("'unsafe-inline'", Directive(policy, "script-src"));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
    }

    [Theory]
    [InlineData("/sign-in")]
    [InlineData("/b/test-a/sign-in")]
    public async Task ThePage_AllowsItsInlineScriptByNonce_AndNeverUnsafeInline(string path)
    {
        await using ApiTestHost host = await HostAsync();
        using HttpClient browser = host.Anonymous();

        (string html, string policy) = await PageAsync(browser, path);

        string scripts = Directive(policy, "script-src");
        Assert.DoesNotContain("'unsafe-inline'", scripts);
        Assert.DoesNotContain("'unsafe-hashes'", scripts);
        Assert.DoesNotContain("'unsafe-inline'", Directive(policy, "default-src"));
        Assert.DoesNotContain("'unsafe-inline'", Directive(policy, "style-src"));
        string nonce = Regex.Match(scripts, "'nonce-([A-Za-z0-9_-]{22})'").Groups[1].Value;
        Assert.NotEmpty(nonce);

        // The import map is the only inline script, and it carries the nonce of this answer. A nonce
        // holds for any line endings, which a hash of the served bytes did not on Windows.
        Match inline = Assert.Single(Regex.Matches(
            html, @"<script(?![^>]*\ssrc\s*=)([^>]*)>.*?</script>", RegexOptions.Singleline));
        Assert.Contains("type=\"importmap\"", inline.Groups[1].Value);
        Assert.Contains($"nonce=\"{nonce}\"", inline.Groups[1].Value);
        Assert.DoesNotContain("<style", html);

        (_, string next) = await PageAsync(browser, path);
        Assert.DoesNotContain(nonce, next);
    }

    private static async Task<(string Html, string Policy)> PageAsync(HttpClient browser, string path)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Accept.ParseAdd("text/html");
        using HttpResponseMessage response = await browser.SendAsync(request, Cancel);
        return (
            await response.Content.ReadAsStringAsync(Cancel),
            Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
    }

    /// <summary>The sources of one directive of the policy, which must be stated exactly once.</summary>
    private static string Directive(string policy, string name) =>
        Assert.Single(policy.Split(';', StringSplitOptions.TrimEntries),
            x => x.StartsWith(name + " ", StringComparison.Ordinal));

    [Theory]
    [InlineData("")]
    [InlineData("/insuranceclaims")]
    public async Task NestedPageUsesTheDeploymentBaseForFrameworkAndBrandAssets(string mount)
    {
        await using ApiTestHost host = await HostAsync(new()
        {
            ["TenantRouting:PathBase"] = mount,
            ["Branding:Brokerages:test-a:LogoPath"] = "/brands/test-a.svg",
        });
        using HttpClient browser = host.Anonymous();
        string html = await browser.GetStringAsync(mount + "/b/test-a/sign-in", Cancel);
        Assert.Contains($"<base href=\"{mount}/\" />", html);
        Assert.Contains($"href=\"{mount}/brands/test-a.svg\"", html);

        Uri app = new(browser.BaseAddress!, mount + "/");
        foreach (string asset in new[] { "_framework/blazor.web.js", "_framework/dotnet.js",
            "fonts/Vazirmatn.woff2", "app.css", "brands/test-a.svg" })
        {
            using HttpResponseMessage response = await browser.GetAsync(new Uri(app, asset), Cancel);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        using HttpResponseMessage session = await browser.GetAsync(new Uri(app, "api/auth/session"), Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, session.StatusCode);

        if (mount.Length != 0)
        {
            using HttpResponseMessage unmounted = await browser.GetAsync("/_framework/blazor.web.js", Cancel);
            Assert.Equal(HttpStatusCode.NotFound, unmounted.StatusCode);
        }
    }

    [Fact]
    public async Task TheScriptAndStyleThePageNames_AreServedByTheSameHost()
    {
        await using ApiTestHost host = await HostAsync();
        using HttpClient browser = host.Anonymous();
        string html = await browser.GetStringAsync("/sign-in", Cancel);

        string[] assets = [.. Regex.Matches(html, "(?:src|href)=\"((?:_framework/|app)[^\"]*\\.(?:js|css))\"")
            .Select(x => x.Groups[1].Value)
            .Distinct()];

        Assert.Contains(assets, x => x.EndsWith(".css", StringComparison.Ordinal));
        Assert.Contains(assets, x => x.Contains("blazor.web", StringComparison.Ordinal));
        foreach (string asset in assets)
        {
            using HttpResponseMessage response = await browser.GetAsync("/" + asset, Cancel);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    /// <summary>
    /// Every endpoint of the interface is public, including those Blazor adds itself: one that is
    /// refused stops the application from starting in the browser. No API endpoint is opened by this.
    /// </summary>
    [Fact]
    public async Task EveryInterfaceEndpoint_IsPublic_AndTheApiKeepsItsPolicies()
    {
        await using ApiTestHost host = await HostAsync();
        RouteEndpoint[] endpoints = [.. host.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.Cast<RouteEndpoint>()];
        bool IsApi(RouteEndpoint x) => x.RoutePattern.RawText!.TrimStart('/').StartsWith("api/", StringComparison.Ordinal);

        Assert.Contains(endpoints, x => x.RoutePattern.RawText!.Contains("resource-collection", StringComparison.Ordinal));
        Assert.All(
            endpoints.Where(x => !IsApi(x)),
            x => Assert.True(x.Metadata.GetMetadata<IAllowAnonymous>() is not null, x.RoutePattern.RawText));
        Assert.Contains(endpoints, x => IsApi(x) && x.Metadata.GetMetadata<IAllowAnonymous>() is null);

        using HttpClient browser = host.Anonymous();
        foreach (RouteEndpoint added in endpoints.Where(
            x => x.RoutePattern.RawText!.Contains("resource-collection", StringComparison.Ordinal)
                && x.RoutePattern.Parameters.Count == 0))
        {
            using HttpResponseMessage response = await browser.GetAsync("/" + added.RoutePattern.RawText!.TrimStart('/'), Cancel);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    /// <summary>
    /// A browser asks for compressed files. A build can leave the compressed copy of a file out, and
    /// the host then answers with nothing, so the application never starts.
    /// </summary>
    [Theory]
    [InlineData("_framework/dotnet.js")]
    [InlineData("_framework/blazor.web.js")]
    [InlineData("app.css")]
    [InlineData("tokens.css")]
    [InlineData("shell.js")]
    public async Task ABrowserThatAcceptsCompression_GetsTheWholeFile(string asset)
    {
        await using ApiTestHost host = await HostAsync();
        using HttpClient browser = host.Anonymous();
        using HttpRequestMessage request = new(HttpMethod.Get, "/" + asset);
        request.Headers.Add("Accept-Encoding", "gzip");

        using HttpResponseMessage response = await browser.SendAsync(request, Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEmpty(await response.Content.ReadAsByteArrayAsync(Cancel));
    }

    [Fact]
    public async Task TheBrandComesFromConfiguration_AndAnUnsafeColourIsIgnored()
    {
        await using ApiTestHost host = await HostAsync(new()
        {
            ["Branding:ProductName"] = "Synthetic configured brand",
            ["Branding:PrimaryColor"] = "#003366",
            ["Branding:AccentColor"] = "red;} body{display:none",
        });
        using HttpClient browser = host.Anonymous();

        string html = await browser.GetStringAsync("/sign-in", Cancel);

        Assert.Contains("--brand-primary:#003366;", html);
        Assert.DoesNotContain("display:none", html);
    }

    [Fact]
    public async Task TheClient_WithoutASession_IsToldThereIsNone()
    {
        await using ApiTestHost host = await HostAsync();
        using HttpClient browser = host.Anonymous();

        using HttpResponseMessage response = await browser.GetAsync("/api/auth/session", Cancel);

        await TenantApiGateTests.AssertProblemAsync(response, HttpStatusCode.Unauthorized, "authentication_required");
        Assert.Null(await new AuthApi(browser).GetSessionAsync(Cancel));
    }

    private static Task<ApiTestHost> HostAsync(Dictionary<string, string>? configuration = null) =>
        ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            ServeUi = true,
            Configuration = configuration ?? [],
        });
}
