using System.Diagnostics;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class BrowserTlsTests
{
    [Fact]
    public async Task BrowserHostsRequireAnHttpsUi()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => ApiTestHost.StartAsync(new ApiTestHost.Settings(null)
        {
            ServeUi = true, PlainHttp = true, BrowserJourney = true,
        }));
        await Assert.ThrowsAsync<ArgumentException>(() => ApiTestHost.StartAsync(new ApiTestHost.Settings(null)
        {
            BrowserJourney = true,
        }));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/insuranceclaims")]
    public async Task ColdRuntimeAndUntrustedPeer(string mount)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("IC_BROWSER_TLS_PROBE") == "1", "Opt-in Chromium HTTPS probe");
        var token = TestContext.Current.CancellationToken;
        await using var peer = await ApiTestHost.StartAsync();
        await using var host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(null)
        {
            ServeUi = true,
            BrowserJourney = true,
            Configuration = new() { ["TenantRouting:PathBase"] = mount },
        });
        Assert.NotEqual(host.CertificatePin, peer.CertificatePin);
        // SQL fixtures contact the server before Playwright starts. Keep the browser profile cold.
        using var client = host.Anonymous();
        using var session = await client.GetAsync(mount + "/api/auth/session", token);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, session.StatusCode);
        host.Timeline?.Mark("host.session-checked");
        ProcessStartInfo start = new("node")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
        };
        start.Environment.Remove(SqlTestTarget.EnvironmentVariable);
        host.Timeline?.Attach(start, mount, 360);
        foreach (var argument in new[] { Path.Combine(AppContext.BaseDirectory, "Browser", "tls-probe.mjs"),
            host.Address.GetLeftPart(UriPartial.Authority), host.CertificatePin, mount, peer.Address.GetLeftPart(UriPartial.Authority) })
            start.ArgumentList.Add(argument);
        using var browser = Process.Start(start)!;
        try
        {
            var errors = browser.StandardError.ReadToEndAsync(token);
            await browser.WaitForExitAsync(token);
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
}
