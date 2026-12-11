using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Encodings.Web;
using InsuranceClaims.Host;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Runs the real API pipeline on a loopback port. The only addition is a test sign-in: sessions do
/// not exist yet, so the test registers which account and membership a session reference stands for.
/// </summary>
internal sealed class ApiTestHost : IAsyncDisposable
{
    private const string Scheme = "TestSession";
    private const string Header = "X-Test-Session";

    private readonly WebApplication app;
    private readonly Sessions sessions;

    private ApiTestHost(WebApplication app)
    {
        this.app = app;
        sessions = app.Services.GetRequiredService<Sessions>();
        Address = new Uri(app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single());
    }

    private Uri Address { get; }

    /// <summary>
    /// Without a connection string, any request that reaches data access fails with 500, so the
    /// tests that use this prove a refusal happens before it.
    /// </summary>
    internal static async Task<ApiTestHost> StartAsync(string? connectionString = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(
            new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Configuration["ConnectionStrings:InsuranceClaims"] = connectionString ?? string.Empty;
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddAntiforgery();
        builder.Services.AddInsuranceClaimsModules();
        builder.Services.AddSingleton<Sessions>();
        builder.Services.AddAuthentication(Scheme)
            .AddScheme<AuthenticationSchemeOptions, SessionHandler>(Scheme, null);

        WebApplication app = builder.Build();
        app.UseInsuranceClaimsApi();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return new ApiTestHost(app);
    }

    internal HttpClient Anonymous() => new() { BaseAddress = Address };

    /// <summary>A client holding a session for the account, with the membership it selected, if any.</summary>
    internal HttpClient SignedIn(Guid accountId, Guid? membershipId)
    {
        string reference = Guid.NewGuid().ToString("N");
        sessions.Items[reference] = (accountId, membershipId);
        HttpClient client = Anonymous();
        client.DefaultRequestHeaders.Add(Header, reference);
        return client;
    }

    public ValueTask DisposeAsync() => app.DisposeAsync();

    private sealed class Sessions
    {
        public ConcurrentDictionary<string, (Guid AccountId, Guid? MembershipId)> Items { get; } = new();
    }

    private sealed class SessionHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        Sessions sessions)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!sessions.Items.TryGetValue(Request.Headers[Header].ToString(), out var session))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            List<Claim> claims = [new(SessionClaimTypes.AccountId, session.AccountId.ToString())];
            if (session.MembershipId is Guid membershipId)
            {
                claims.Add(new(SessionClaimTypes.MembershipId, membershipId.ToString()));
            }

            ClaimsPrincipal principal = new(new ClaimsIdentity(claims, Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }
}
