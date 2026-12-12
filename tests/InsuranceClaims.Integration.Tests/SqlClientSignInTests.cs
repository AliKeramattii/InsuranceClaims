using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using InsuranceClaims.Client.Auth;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The sign-in flow end to end (AC-T033-03 and 06): one host serves the interface and the API over
/// HTTPS on the real database, and the interface's own client code signs in, reads its session and
/// signs out. A cookie jar stands in for the browser's.
/// </summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlClientSignInTests(SqlSchemaFixture schema)
{
    private const string DevCaptcha = "dev-captcha-pass";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task InDevelopment_TheClientSignsIn_WithPasswordAndCode_AndSignsOut()
    {
        await using Setup s = await Setup.StartAsync(schema, Environments.Development);
        CookieContainer cookies = new();
        using HttpClient browser = s.Host.Anonymous(cookies);
        AuthApi api = new(browser);

        using HttpResponseMessage page = await browser.GetAsync("/sign-in", Cancel);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Null(await api.GetSessionAsync(Cancel));

        SignInResult started = await api.SignInAsync(s.Login, s.Password, DevCaptcha, null, Cancel);
        Assert.Equal(SignInStep.CodeRequired, started.Step);
        // The password alone is no session.
        Assert.Null(await api.GetSessionAsync(Cancel));

        Assert.Null(await api.CompleteSignInAsync(s.LatestCode, Cancel));
        SessionInfo? session = await api.GetSessionAsync(Cancel);
        Assert.NotNull(session);
        Assert.Equal(AuthLevels.Mfa, session.AuthLevel);
        Assert.Equal(await s.OrganizationNameAsync(), session.OrganizationName);
        Cookie held = cookies.GetCookies(s.Host.Address)[SessionCookie.Name]!;
        Assert.True(held.HttpOnly);
        Assert.True(held.Secure);

        // A copy of the cookie, as a thief would keep it.
        CookieContainer copied = new();
        copied.Add(s.Host.Address, new Cookie(held.Name, held.Value, "/") { Secure = true });
        using HttpClient copy = s.Host.Anonymous(copied);

        Assert.Null(await api.SignOutAsync(Cancel));
        Assert.Null(await api.GetSessionAsync(Cancel));
        Assert.Null(await new AuthApi(copy).GetSessionAsync(Cancel));
    }

    [Fact]
    public async Task Refusals_ReachTheClientAsCodes_WithATraceId()
    {
        await using Setup s = await Setup.StartAsync(schema, Environments.Development);
        using HttpClient browser = s.Host.Anonymous();
        AuthApi api = new(browser);

        SignInResult captcha = await api.SignInAsync(s.Login, s.Password, "not-the-dev-value", null, Cancel);
        SignInResult password = await api.SignInAsync(s.Login, "Synthetic-wrong-password", DevCaptcha, null, Cancel);

        Assert.Equal("captcha_rejected", captcha.Error?.Code);
        Assert.Equal("invalid_credentials", password.Error?.Code);
        Assert.False(string.IsNullOrEmpty(password.Error?.TraceId));
        Assert.Null(await api.GetSessionAsync(Cancel));
    }

    /// <summary>Production with a working stand-in provider: the public Dev value is just a wrong answer.</summary>
    [Fact]
    public async Task OutsideDevelopment_TheDevCaptchaValue_IsRefused()
    {
        await using Setup s = await Setup.StartAsync(schema, Environments.Production);
        using HttpClient browser = s.Host.Anonymous();

        SignInResult result = await new AuthApi(browser).SignInAsync(s.Login, s.Password, DevCaptcha, null, Cancel);

        Assert.Equal(SignInStep.Failed, result.Step);
        Assert.Equal("captcha_rejected", result.Error?.Code);
    }

    [Fact]
    public async Task ASessionWhoseMembershipEnded_IsNoSessionForTheClient()
    {
        await using Setup s = await Setup.StartAsync(schema, Environments.Development);
        using HttpClient browser = await s.Host.SignedInAsync(
            s.Data.A.Broker.AccountId, s.Data.A.Broker.MembershipId, s.Data.A.Broker.OrganizationId);
        AuthApi api = new(browser);
        Assert.NotNull(await api.GetSessionAsync(Cancel));

        await s.EndMembershipAsync();

        using HttpResponseMessage response = await browser.GetAsync("/api/auth/session", Cancel);
        await TenantApiGateTests.AssertProblemAsync(response, HttpStatusCode.Forbidden, "access_denied");
        Assert.Null(await api.GetSessionAsync(Cancel));
    }

    /// <summary>The organization of the session chooses the brand; another one's is never sent.</summary>
    [Fact]
    public async Task TheSession_CarriesTheBrandOfItsOrganization_OnlyIts()
    {
        await using Setup s = await Setup.StartAsync(schema, Environments.Development, data => new()
        {
            ["Branding:Brokerages:test-a:OrganizationId"] = data.A.Broker.OrganizationId.ToString(),
            ["Branding:Brokerages:test-a:ProductName"] = "Synthetic brand A",
            ["Branding:Brokerages:test-b:OrganizationId"] = data.B.Broker.OrganizationId.ToString(),
            ["Branding:Brokerages:test-b:ProductName"] = "Synthetic brand B",
        });
        using HttpClient first = await s.Host.SignedInAsync(
            s.Data.A.Broker.AccountId, s.Data.A.Broker.MembershipId, s.Data.A.Broker.OrganizationId);
        using HttpClient second = await s.Host.SignedInAsync(
            s.Data.B.Broker.AccountId, s.Data.B.Broker.MembershipId, s.Data.B.Broker.OrganizationId);

        BrandInfo? a = (await new AuthApi(first).GetSessionAsync(Cancel))?.Brand;
        BrandInfo? b = (await new AuthApi(second).GetSessionAsync(Cancel))?.Brand;

        Assert.Equal(("test-a", "Synthetic brand A"), (a?.Key, a?.ProductName));
        Assert.Equal(("test-b", "Synthetic brand B"), (b?.Key, b?.ProductName));
    }

    /// <summary>A synthetic brokerage administrator, so sign-in needs the code.</summary>
    private sealed class Setup : IAsyncDisposable
    {
        private readonly string connectionString;
        private readonly StringWriter devOutput;

        private Setup(string connectionString, TwoTenants data, ApiTestHost host, StringWriter devOutput)
        {
            this.connectionString = connectionString;
            this.devOutput = devOutput;
            Data = data;
            Host = host;
        }

        internal TwoTenants Data { get; }

        internal ApiTestHost Host { get; }

        internal string Login { get; } = $"synthetic-{Guid.NewGuid():N}@example.invalid";

        /// <summary>Generated for each run; no password is written in the repository.</summary>
        internal string Password { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));

        /// <summary>The newest code the Dev provider has shown on its console.</summary>
        internal string LatestCode =>
            Regex.Matches(devOutput.ToString(), @"\[DEV ONLY\] One-time code: ([0-9]{6})")[^1].Groups[1].Value;

        /// <summary>In Development the product's own Dev providers; otherwise stand-ins of the test.</summary>
        internal static async Task<Setup> StartAsync(
            SqlSchemaFixture schema,
            string environment,
            Func<TwoTenants, Dictionary<string, string>>? configuration = null)
        {
            string connectionString = schema.RequireConnectionString();
            TwoTenants data = await TwoTenants.SeedAsync(connectionString);
            await data.GrantRoleAsync(data.A.Broker, RoleTypes.BrokerageAdmin);
            bool development = environment == Environments.Development;
            StringWriter devOutput = new();
            ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString)
            {
                Environment = environment,
                ServeUi = true,
                Configuration = configuration?.Invoke(data) ?? [],
                UseDevConsoleOtp = development,
                UseDevTestCaptcha = development,
                WithProviders = !development,
                ConfigureServices = development
                    ? services => services.AddSingleton(new DevConsole(devOutput))
                    : null,
            });

            Setup setup = new(connectionString, data, host, devOutput);
            await setup.AddCredentialsAsync();
            return setup;
        }

        internal async Task<string> OrganizationNameAsync()
        {
            await using OrgDbContext org = OrgDbContext.Create(connectionString);
            return await org.Organizations.AsNoTracking()
                .Where(x => x.OrganizationId == Data.A.Broker.OrganizationId)
                .Select(x => x.DisplayName)
                .SingleAsync(Cancel);
        }

        internal async Task EndMembershipAsync()
        {
            await using OrgDbContext org = OrgDbContext.Create(connectionString);
            Assert.Equal(1, await org.Database.ExecuteSqlAsync(
                $"UPDATE dbo.Org_Membership SET MembershipState = 'Inactive' WHERE MembershipId = {Data.A.Broker.MembershipId}",
                Cancel));
        }

        public async ValueTask DisposeAsync()
        {
            await Host.DisposeAsync();
            await Data.DisposeAsync();
        }

        private async Task AddCredentialsAsync()
        {
            await using IamDbContext iam = IamDbContext.Create(connectionString);
            iam.Add(SqlAuthenticationTests.NewCredential(Data.A.Broker.AccountId, Login, new Passwords().Hash(Password)));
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
