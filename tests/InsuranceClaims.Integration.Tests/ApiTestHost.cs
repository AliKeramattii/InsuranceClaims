using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Encodings.Web;
using System.Text.Json;
using InsuranceClaims.Host;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Runs the real API pipeline over HTTPS on a loopback port, with a throwaway certificate that only
/// the test clients trust. With a database, sessions, cookies and CSRF are the product's own; the
/// tests add only stand-ins for the CAPTCHA and SMS providers, a clock they can move, and a log
/// they can read.
/// </summary>
internal sealed class ApiTestHost : IAsyncDisposable
{
    private const string TestScheme = "TestSession";
    private const string TestHeader = "X-Test-Session";

    private readonly WebApplication app;
    private readonly X509Certificate2 certificate;

    private ApiTestHost(WebApplication app, X509Certificate2 certificate, Fakes fakes)
    {
        this.app = app;
        this.certificate = certificate;
        Clock = fakes.Clock;
        Codes = fakes.Codes;
        Logs = fakes.Logs;
        Address = new Uri(app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single());
    }

    internal Uri Address { get; }
    internal string MountPath => app.Configuration["TenantRouting:PathBase"] ?? "";

    internal string CertificatePin => Convert.ToBase64String(
        SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));

    internal TestClock Clock { get; }

    internal CapturedCodes Codes { get; }

    internal CapturedLogs Logs { get; }

    internal IServiceProvider Services => app.Services;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Without a database: any request that reaches data access fails with 500, so the tests that use
    /// this prove a refusal happens before it. Only such a host accepts the test-only sign-in of
    /// <see cref="SignedInWithoutDatabaseAsync"/>.
    /// </summary>
    internal static Task<ApiTestHost> StartAsync() => StartAsync(new Settings(ConnectionString: null)
    {
        AllowTestSignIn = true,
    });

    /// <summary>Over a database: only real sessions, with stand-in providers.</summary>
    internal static Task<ApiTestHost> StartAsync(string connectionString) =>
        StartAsync(new Settings(connectionString) { WithProviders = true });

    internal static async Task<ApiTestHost> StartAsync(Settings settings)
    {
        Fakes fakes = new();
        X509Certificate2 certificate = CreateCertificate();
        // The interface finds its files by the application's name, so a host that serves it takes the
        // product's name; the settings below override anything that name could load from the machine.
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = settings.Environment,
            ApplicationName = settings.ServeUi ? typeof(ApplicationComposition).Assembly.GetName().Name : null,
        });
        builder.Configuration["ConnectionStrings:InsuranceClaims"] = settings.ConnectionString ?? string.Empty;
        builder.Configuration["Authentication:OtpKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        builder.Configuration["Authentication:UseDevelopmentOtpSink"] = settings.UseDevelopmentOtpSink ? "true" : "false";
        builder.Configuration["Authentication:UseDevConsoleOtp"] = settings.UseDevConsoleOtp ? "true" : "false";
        builder.Configuration["Authentication:UseDevTestCaptcha"] = settings.UseDevTestCaptcha ? "true" : "false";
        builder.Configuration["Identity:PhoneProtectionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        builder.Configuration["Files:UseDevLocalStore"] = settings.UseDevFileStore ? "true" : "false";
        builder.Configuration["Files:UseDevScanner"] = settings.UseDevScanner ? "true" : "false";
        builder.Configuration["Files:DevStorePath"] = settings.DevStorePath;
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen =>
        {
            if (settings.UseSni)
            {
                listen.UseHttps(https => https.ServerCertificateSelector = (_, _) => certificate);
            }
            else if (!settings.PlainHttp)
            {
                listen.UseHttps(certificate);
            }
        }));
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Trace);
        builder.Logging.AddProvider(fakes.Logs);
        builder.Logging.AddFilter<CapturedLogs>(null, LogLevel.Trace);
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddSingleton<TimeProvider>(fakes.Clock);
        if (settings.WithProviders)
        {
            builder.Services.AddSingleton<IOtpDelivery>(fakes.Codes);
            builder.Services.AddSingleton<ICaptchaVerifier>(new FakeCaptcha());
        }

        builder.Services.AddInsuranceClaimsModules();
        if (settings.ServeUi)
        {
            builder.Services.AddInsuranceClaimsUi();
        }

        foreach ((string key, string value) in settings.Configuration)
        {
            builder.Configuration[key] = value;
        }

        settings.ConfigureServices?.Invoke(builder.Services);
        if (settings.ServeStaticAssets || settings.ServeUi)
        {
            builder.Configuration[WebHostDefaults.StaticWebAssetsKey] =
                Path.Combine(AppContext.BaseDirectory, "InsuranceClaims.Host.staticwebassets.runtime.json");
            builder.WebHost.UseStaticWebAssets();
        }

        if (settings.AllowTestSignIn)
        {
            builder.Services.AddSingleton<TestSessions>();
            builder.Services.AddAuthentication(TestScheme)
                .AddScheme<AuthenticationSchemeOptions, TestSignInHandler>(TestScheme, options =>
                    options.ForwardDefaultSelector = http =>
                        http.Request.Headers.ContainsKey(TestHeader) ? null : SessionCookie.Scheme);
        }

        WebApplication app = builder.Build();
        app.UseInsuranceClaimsApi();
        if (settings.ServeStaticAssets && !settings.ServeUi)
        {
            // As Program.cs does, from the manifest the host project built.
            app.MapStaticAssets(
                Path.Combine(AppContext.BaseDirectory, "InsuranceClaims.Host.staticwebassets.endpoints.json"))
                .AllowAnonymous();
        }

        if (settings.ServeUi)
        {
            app.MapInsuranceClaimsUi();
        }

        settings.ExtraEndpoints?.Invoke(app);
        await app.StartAsync(Cancel);
        return new ApiTestHost(app, certificate, fakes);
    }

    /// <summary>A browser-like client with its own cookie jar and no session.</summary>
    internal HttpClient Anonymous(CookieContainer? cookies = null) => new(new HttpClientHandler
    {
        CookieContainer = cookies ?? new CookieContainer(),
        AllowAutoRedirect = false,
        ServerCertificateCustomValidationCallback = (_, presented, _, _) =>
            presented?.Thumbprint == certificate.Thumbprint,
    })
    {
        BaseAddress = Address,
    };

    /// <summary>A browser at a distinct loopback address, still subject to the real HTTP rate limiter.</summary>
    internal HttpClient AnonymousFromLoopback(IPAddress sourceAddress, CookieContainer? cookies = null)
    {
        if (!IPAddress.IsLoopback(sourceAddress) || sourceAddress.AddressFamily != AddressFamily.InterNetwork)
        {
            throw new ArgumentException("The client source must be an IPv4 loopback address.", nameof(sourceAddress));
        }

        return new HttpClient(new SocketsHttpHandler
        {
            CookieContainer = cookies ?? new CookieContainer(),
            AllowAutoRedirect = false,
            SslOptions = new()
            {
                RemoteCertificateValidationCallback = (_, presented, _, _) =>
                    presented?.GetCertHashString() == certificate.Thumbprint,
            },
            ConnectCallback = async (context, token) =>
            {
                Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    socket.Bind(new IPEndPoint(sourceAddress, 0));
                    await socket.ConnectAsync(context.DnsEndPoint, token);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        }) { BaseAddress = Address };
    }

    /// <summary>Fetches the antiforgery token for whoever the client currently is and sends it from now on.</summary>
    internal static async Task AddCsrfTokenAsync(HttpClient client, string path = "/api/auth/antiforgery")
    {
        JsonElement body = await client.GetFromJsonAsync<JsonElement>(path, Cancel);
        string header = body.GetProperty("headerName").GetString()!;
        client.DefaultRequestHeaders.Remove(header);
        client.DefaultRequestHeaders.Add(header, body.GetProperty("token").GetString());
    }

    /// <summary>
    /// A client with a real session: the record is created by the product's session service and the
    /// cookie is the one the sign-in endpoint would set. The password and code steps are tested apart.
    /// </summary>
    internal async Task<HttpClient> SignedInAsync(
        Guid accountId, Guid? membershipId, Guid? organizationId, string authLevel = AuthLevels.Mfa,
        IPAddress? sourceAddress = null, CookieContainer? sessionCookies = null)
    {
        string reference;
        await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
        {
            reference = await scope.ServiceProvider.GetRequiredService<SessionService>()
                .IssueAsync(accountId, membershipId, organizationId, authLevel,
                    scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow(), Cancel)
                ?? throw new InvalidOperationException("The test membership cannot issue a staff session.");
        }

        CookieAuthenticationOptions options = app.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(SessionCookie.Scheme);
        string ticket = options.TicketDataFormat.Protect(
            new AuthenticationTicket(SessionCookie.TicketFor(reference), SessionCookie.Scheme));
        CookieContainer cookies = sessionCookies ?? new();
        cookies.Add(Address, new Cookie(SessionCookie.Name, ticket, "/") { Secure = true });

        HttpClient client = sourceAddress is null ? Anonymous(cookies) : AnonymousFromLoopback(sourceAddress, cookies);
        await AddSessionCsrfTokenAsync(client);
        return client;
    }

    /// <summary>
    /// A principal without any session record, for refusals that must happen before data access.
    /// </summary>
    internal async Task<HttpClient> SignedInWithoutDatabaseAsync(Guid accountId, Guid? membershipId, Guid? platformGrantId = null,
        string platformAuthLevel = AuthLevels.Mfa)
    {
        string reference = Guid.NewGuid().ToString("N");
        app.Services.GetRequiredService<TestSessions>().Items[reference] = (accountId, membershipId, platformGrantId, platformAuthLevel);
        HttpClient client = Anonymous();
        client.DefaultRequestHeaders.Add(TestHeader, reference);
        await AddSessionCsrfTokenAsync(client);
        return client;
    }

    private Task AddSessionCsrfTokenAsync(HttpClient client) =>
        AddCsrfTokenAsync(client, MountPath + "/api/auth/antiforgery");

    public async ValueTask DisposeAsync()
    {
        await app.DisposeAsync();
        certificate.Dispose();
    }

    private static X509Certificate2 CreateCertificate()
    {
        using RSA key = RSA.Create(2048);
        CertificateRequest request = new("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        SubjectAlternativeNameBuilder names = new();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using X509Certificate2 created = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        // Windows TLS cannot use a key that exists only in memory, so it is reloaded from PKCS#12.
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), password: null);
    }

    internal sealed record Settings(string? ConnectionString)
    {
        internal bool UseSni { get; init; }
        public string Environment { get; init; } = Environments.Production;

        public bool WithProviders { get; init; }

        public bool AllowTestSignIn { get; init; }

        public bool UseDevelopmentOtpSink { get; init; }

        public bool UseDevConsoleOtp { get; init; }

        public bool UseDevTestCaptcha { get; init; }

        public bool UseDevFileStore { get; init; }

        public bool UseDevScanner { get; init; }

        public string? DevStorePath { get; init; }

        public bool PlainHttp { get; init; }

        /// <summary>Endpoints a test adds to the product's own, mapped the way a new feature would.</summary>
        public Action<IEndpointRouteBuilder>? ExtraEndpoints { get; init; }

        /// <summary>Registrations made after the product's own, to inject a failure or a stand-in.</summary>
        public Action<IServiceCollection>? ConfigureServices { get; init; }

        /// <summary>Also serve the host's static files, which include the OpenAPI contracts.</summary>
        public bool ServeStaticAssets { get; init; }

        /// <summary>Serve the interface as well, with its static files, as the host does.</summary>
        public bool ServeUi { get; init; }

        public Dictionary<string, string> Configuration { get; init; } = [];
    }

    private sealed class Fakes
    {
        public TestClock Clock { get; } = new();

        public CapturedCodes Codes { get; } = new();

        public CapturedLogs Logs { get; } = new();
    }

    private sealed class FakeCaptcha : ICaptchaVerifier
    {
        public bool IsConfigured => true;

        public Task<bool> VerifyAsync(string response, CancellationToken cancellationToken) =>
            Task.FromResult(response == SyntheticCaptcha);
    }

    internal const string SyntheticCaptcha = "synthetic-captcha-pass";

    private sealed class TestSessions
    {
        public ConcurrentDictionary<string, (Guid AccountId, Guid? MembershipId, Guid? PlatformGrantId, string PlatformAuthLevel)>
            Items { get; } = new();
    }

    private sealed class TestSignInHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        TestSessions sessions)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            string reference = Request.Headers[TestHeader].ToString();
            if (!sessions.Items.TryGetValue(reference, out var session))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            List<Claim> claims = [new(SessionClaimTypes.AccountId, session.AccountId.ToString())];
            if (session.MembershipId is Guid membershipId)
            {
                claims.Add(new(SessionClaimTypes.MembershipId, membershipId.ToString()));
            }
            if (session.PlatformGrantId is Guid platformGrantId)
            {
                claims.Add(new(SessionClaimTypes.PlatformGrantId, platformGrantId.ToString()));
                claims.Add(new(SessionClaimTypes.SessionId, reference));
                claims.Add(new(SessionClaimTypes.AuthLevel, session.PlatformAuthLevel));
            }

            ClaimsPrincipal principal = new(new ClaimsIdentity(claims, Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }
}

/// <summary>The real time, plus whatever a test has moved it forward by.</summary>
internal sealed class TestClock : TimeProvider
{
    private TimeSpan ahead;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + ahead;

    internal void Advance(TimeSpan by) => ahead += by;
}

/// <summary>Stands in for the SMS provider and keeps the codes it was asked to send.</summary>
internal sealed class CapturedCodes : IOtpDelivery
{
    private readonly ConcurrentQueue<string> sent = new();

    public bool IsConfigured => true;

    internal bool Fails { get; set; }

    internal int Count => sent.Count;

    internal string Latest => sent.Last();

    public Task DeliverAsync(OtpDeliveryRequest request, CancellationToken cancellationToken)
    {
        if (Fails)
        {
            throw new InvalidOperationException($"Synthetic provider failure for {request.Code}");
        }

        sent.Enqueue(request.Code);
        return Task.CompletedTask;
    }
}

/// <summary>Every message the application logs, at every level, with its exception text.</summary>
internal sealed class CapturedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<string> entries = new();

    internal string All => string.Join('\n', entries);

    public ILogger CreateLogger(string categoryName) => new Writer(entries, categoryName);

    public void Dispose()
    {
    }

    private sealed class Writer(ConcurrentQueue<string> entries, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            entries.Enqueue($"{category}: {formatter(state, exception)} {exception}");
    }
}
