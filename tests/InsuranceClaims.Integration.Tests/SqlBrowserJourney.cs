using System.Diagnostics;
using System.Text.Json;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;

namespace InsuranceClaims.Integration.Tests;

public sealed partial class SqlAuthenticationTests
{
    [Fact]
    public async Task BrowserCompletesTheCaseJourneyAcrossTwoMemberships()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("IC_TEST_BROWSER") == "1",
            "Run the opt-in Playwright test through scripts/Test-SqlIntegration.ps1 -Browser.");
        string mount = Environment.GetEnvironmentVariable("IC_TEST_BROWSER_MOUNT") ?? "";
        foreach (int width in new[] { 1280, 360 })
        {
            await RunViewportAsync(schema, width, mount);
        }
    }

    private static async Task RunViewportAsync(SqlSchemaFixture schema, int width, string mount)
    {
        // Browser contexts isolate cookies. Separate hosts and fixtures also isolate the IP budget and OTP state.
        string connection = schema.RequireConnectionString();
        DirectoryInfo files = Directory.CreateTempSubdirectory("ic-browser-");
        try
        {
            await using Scenario s = await Scenario.StartAsync(schema, settings: data => new(connection)
            {
                Environment = "Development",
                ServeUi = true,
                BrowserJourney = true,
                WithProviders = true,
                UseDevFileStore = true,
                UseDevScanner = true,
                DevStorePath = files.FullName,
                Configuration = BrandConfiguration(data, mount),
                ConfigureServices = SumCaptchaTests.UseBuiltIn,
            });
            Guid otherMembership = Guid.NewGuid();
            await using (OrgDbContext org = OrgDbContext.Create(connection))
            {
                org.Add(new Membership
                {
                    MembershipId = otherMembership,
                    AccountId = s.Data.A.Broker.AccountId,
                    OrganizationId = s.Data.B.Broker.OrganizationId,
                    MembershipState = "Active",
                    EffectiveFrom = Now,
                });
                await org.SaveChangesAsync(Cancel);
            }

            Broker other = s.Data.B.Broker with
            {
                AccountId = s.Data.A.Broker.AccountId,
                MembershipId = otherMembership,
            };
            await s.Data.GrantRoleAsync(other, RoleTypes.BrokerageAdmin);
            await s.Data.GrantRoleAsync(other, RoleTypes.Operator, TenantOperations.ReadCase);

            await RunBrowserAsync(s, otherMembership, width, mount);
        }
        finally
        {
            files.Delete(recursive: true);
        }
    }

    internal static Dictionary<string, string> BrandConfiguration(TwoTenants data, string mount) => new()
    {
        ["TenantRouting:PathBase"] = mount,
        ["Branding:Brokerages:test-a:OrganizationId"] = data.A.Broker.OrganizationId.ToString(),
        ["Branding:Brokerages:test-a:ProductName"] = "کارگزاری آزمایشی الف",
        ["Branding:Brokerages:test-a:LogoPath"] = "/brands/test-a.svg",
        ["Branding:Brokerages:test-a:PrimaryColor"] = "#0B3D4A",
        ["Branding:Brokerages:test-a:AccentColor"] = "#5EEAD4",
        ["Branding:Brokerages:test-b:OrganizationId"] = data.B.Broker.OrganizationId.ToString(),
        ["Branding:Brokerages:test-b:ProductName"] = "کارگزاری آزمایشی ب",
        ["Branding:Brokerages:test-b:LogoPath"] = "/brands/test-b.svg",
        ["Branding:Brokerages:test-b:PrimaryColor"] = "#3B1F4E",
        ["Branding:Brokerages:test-b:AccentColor"] = "#FBBF24",
    };

    private static async Task RunBrowserAsync(Scenario s, Guid otherMembership, int width, string mount)
    {
        ProcessStartInfo start = new("node")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Browser", "ui-real.mjs"));
        start.Environment.Remove(SqlTestTarget.EnvironmentVariable);
        s.Host.Timeline?.Attach(start, mount, width);
        using Process browser = Process.Start(start) ?? throw new InvalidOperationException("Could not start Node.js.");
        try
        {
            string input = JsonSerializer.Serialize(new
            {
                width,
                mount,
                origin = s.Host.Address.GetLeftPart(UriPartial.Authority),
                pin = s.Host.CertificatePin,
                login = s.Login,
                password = s.Password,
                memberA = s.Data.A.Broker.MembershipId,
                memberB = otherMembership,
                ownCaseB = s.Data.B.CaseId,
            });
            browser.StandardInput.AutoFlush = true;
            await browser.StandardInput.WriteLineAsync(input.AsMemory(), Cancel);
            int sentCodes = 0;
            string? browserFailure = null;
            const string failurePrefix = "JOURNEY_FAILURE ";
            while (await browser.StandardOutput.ReadLineAsync(Cancel) is string line)
            {
                if (line == "otp")
                {
                    Assert.True(s.Host.Codes.Count > sentCodes, $"Viewport {width}: the synthetic SMS provider did not deliver a new code.");
                    sentCodes = s.Host.Codes.Count;
                    await browser.StandardInput.WriteLineAsync(s.Host.Codes.Latest.AsMemory(), Cancel);
                }
                else if (line == "advance")
                {
                    s.Host.Clock.Advance(TimeSpan.FromMinutes(2));
                    await browser.StandardInput.WriteLineAsync("advanced".AsMemory(), Cancel);
                }
                else if (line.StartsWith(failurePrefix, StringComparison.Ordinal))
                {
                    browserFailure = line[failurePrefix.Length..];
                }
                else
                {
                    TestContext.Current.TestOutputHelper?.WriteLine(line);
                }
            }

            await browser.WaitForExitAsync(Cancel);
            Assert.True(browser.ExitCode == 0,
                $"Viewport {width}, mount '{(mount.Length == 0 ? "/" : mount)}': browser exit {browser.ExitCode}. "
                + (browserFailure ?? "No browser diagnostics were emitted."));
            Assert.True(sentCodes == 2, $"Viewport {width}: expected two delivered OTPs, got {sentCodes}.");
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
