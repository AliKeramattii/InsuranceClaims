using System.Net;
using InsuranceClaims.Modules.Iam.Api;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

public sealed class PlatformRoleGrantDirectoryTests
{
    internal const string GrantDirectoryPath = "/api/platform/role-grants";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public void DirectoryProjectsOnlyGrantMetadataAndPaginatesInSqlServer()
    {
        using IamDbContext database = IamDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        string sql = PlatformRoleGrantDirectory.Page(database, 2).ToQueryString();

        Assert.Contains("[Iam_PlatformRoleGrant]", sql, StringComparison.Ordinal);
        Assert.Matches(@"ORDER BY \[\w+\]\.\[EffectiveFrom\] DESC, \[\w+\]\.\[PlatformGrantId\] DESC", sql);
        Assert.Contains("FETCH NEXT", sql, StringComparison.Ordinal);
        foreach (string field in new[] { "AuthorityDecisionId", "OwnerApprovalEvidenceId", "IdentityEvidenceId", "PasswordVerifier" })
        {
            Assert.DoesNotContain(field, sql, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task DirectoryRequiresAPlatformMfaSessionAndValidatesInputBeforeLookup()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            AllowTestSignIn = true,
            ConfigureServices = services => services.AddScoped(_ => new IamDbContext(new DbContextOptions<IamDbContext>())),
        });
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        using HttpClient password = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid(), platformAuthLevel: AuthLevels.Password);
        using HttpClient platform = await host.SignedInWithoutDatabaseAsync(
            Guid.NewGuid(), membershipId: null, platformGrantId: Guid.NewGuid());

        foreach (string path in new[] { GrantDirectoryPath, $"{GrantDirectoryPath}/{Guid.NewGuid()}" })
        {
            using HttpResponseMessage challenge = await anonymous.GetAsync(path, Cancel);
            await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
            using HttpResponseMessage denied = await member.GetAsync(path, Cancel);
            await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
            using HttpResponseMessage missingMfa = await password.GetAsync(path, Cancel);
            await AssertProblemAsync(missingMfa, HttpStatusCode.Forbidden, "access_denied");
        }

        foreach (string page in new[] { "0", "-1", "42949673", "invalid" })
        {
            using HttpResponseMessage invalid = await platform.GetAsync($"{GrantDirectoryPath}?page={page}", Cancel);
            await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "invalid_request");
        }
        foreach (string id in new[] { "invalid", Guid.Empty.ToString() })
        {
            using HttpResponseMessage invalid = await platform.GetAsync($"{GrantDirectoryPath}/{id}", Cancel);
            await AssertProblemAsync(invalid, HttpStatusCode.NotFound, "resource_unavailable");
        }
    }
}
