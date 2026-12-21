using System.Diagnostics;
using System.Net;
using System.Text.Json;
using InsuranceClaims.Modules.Org.Contracts;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed partial class SqlAssessmentTests
{
    [Fact]
    public async Task BrowserCompletesTheAssessmentJourney()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("IC_TEST_BROWSER_ASSESSMENTS") == "1",
            "Run through scripts/Test-SqlIntegration.ps1 -BrowserAssessments.");
        string mount = Environment.GetEnvironmentVariable("IC_TEST_BROWSER_MOUNT") ?? "";
        foreach ((int width, int height) in new[] { (360, 800), (390, 844), (768, 1024), (1440, 1024) })
        {
            await using Scenario scenario = await Scenario.StartAsync(schema, mount);
            var broker = scenario.Data.A.Broker;
            var foreign = scenario.Data.B.Broker;
            await scenario.Data.GrantRoleAsync(broker, RoleTypes.Broker, TenantOperations.ReadCase);
            await scenario.Data.GrantRoleAsync(foreign, RoleTypes.Broker, TenantOperations.ReadCase);
            Member assessor = await scenario.AddMemberAsync(scenario.Data.A, RoleTypes.Assessor);
            Guid caseId = await scenario.AddReviewedCaseAsync(scenario.Data.A);
            await scenario.Data.ExecuteAsync(
                "UPDATE dbo.Case_CaseRecord SET AccidentKind = 'SingleVehicle', LossKind = 'Financial' WHERE CaseId = @id", caseId);
            await RunBrowserAsync(scenario.Host, width, height, caseId,
                (broker.AccountId, broker.MembershipId, broker.OrganizationId),
                (assessor.AccountId, assessor.MembershipId, assessor.OrganizationId),
                (foreign.AccountId, foreign.MembershipId, foreign.OrganizationId));
        }
    }

    private static async Task RunBrowserAsync(ApiTestHost host, int width, int height, Guid caseId,
        (Guid Account, Guid Membership, Guid Organization) broker,
        (Guid Account, Guid Membership, Guid Organization) assessor,
        (Guid Account, Guid Membership, Guid Organization) foreign)
    {
        string mount = host.MountPath;
        async Task<object[]> SessionAsync((Guid Account, Guid Membership, Guid Organization) actor)
        {
            CookieContainer session = new();
            using HttpClient client = await host.SignedInAsync(actor.Account, actor.Membership, actor.Organization,
                sessionCookies: session);
            return [.. session.GetCookies(host.Address).Cast<Cookie>()
                .Where(cookie => cookie.Name == "__Host-ic_session")
                .Select(cookie => new { name = cookie.Name, value = cookie.Value })];
        }

        string input = JsonSerializer.Serialize(new
        {
            origin = host.Address.GetLeftPart(UriPartial.Authority),
            pin = host.CertificatePin,
            mount, width, height, caseId,
            broker = await SessionAsync(broker),
            assessor = await SessionAsync(assessor),
            foreign = await SessionAsync(foreign),
        });

        ProcessStartInfo start = new("node")
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Browser", "ui-assessment-sql.mjs"));
        start.Environment.Remove(SqlTestTarget.EnvironmentVariable);
        host.Timeline?.Attach(start, mount, width);
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Node.js.");
        try
        {
            Task<string> errors = process.StandardError.ReadToEndAsync(Cancel);
            await process.StandardInput.WriteLineAsync(input.AsMemory(), Cancel);
            process.StandardInput.Close();
            await process.WaitForExitAsync(Cancel);
            Assert.True(process.ExitCode == 0, $"Viewport {width}×{height}, mount '{mount}': {await errors}");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }
    }
}
