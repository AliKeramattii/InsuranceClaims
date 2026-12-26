using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using InsuranceClaims.Modules.Iam.Api;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace InsuranceClaims.Modules.Iam;

/// <summary>
/// Composition entry point of the module that owns identity, authentication, sessions, revocation and platform roles.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class IamModule
{
    public static IServiceCollection AddIamModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<IamDbContext>(IamDbContext.TablePrefix);
        services.AddHealthChecks().AddCheck<SessionReadinessCheck>("session-database", timeout: TimeSpan.FromSeconds(3));
        services.TryAddSingleton(TimeProvider.System);

        services.AddAuthentication(SessionCookie.Selector)
            .AddPolicyScheme(SessionCookie.Selector, null,
                options => options.ForwardDefaultSelector = SessionCookie.SelectScheme)
            .AddCookie(SessionCookie.Scheme, SessionCookie.Configure)
            .AddCookie(SessionCookie.PersonalScheme, SessionCookie.ConfigurePersonal);
        // Deny by default: an endpoint without a policy of its own gets the fallback, which nobody passes.
        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAssertion(_ => false).Build();
            options.AddPolicy(AccessPolicies.SignedIn, policy => policy.RequireAuthenticatedUser());
            options.AddPolicy(PlatformOrganizationAccess.Policy, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => context.Resource is HttpContext http
                    && PlatformOrganizationAccess.IsAllowed(context.User, http)));
            options.AddPolicy(AccessPolicies.Personal, policy => policy
                .AddAuthenticationSchemes(SessionCookie.PersonalScheme)
                .RequireAuthenticatedUser()
                .RequireClaim(SessionClaimTypes.AuthLevel, AuthLevels.Otp)
                .RequireAssertion(context => !context.User.HasClaim(claim => claim.Type == SessionClaimTypes.MembershipId)));
        });
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemAuthorizationResults>();
        services.AddScoped<PlatformGrants>();
        services.AddScoped<SessionService>();
        services.AddScoped<IOrganizationSessions, OrganizationSessions>();
        services.AddScoped<OtpChallenges>();
        services.AddScoped<PersonalSignIn>();
        services.AddScoped<StaffSignIn>();
        services.AddScoped<FreshActionMfa>();
        services.AddScoped<IFreshMfaEvidence>(services => services.GetRequiredService<FreshActionMfa>());
        services.AddSingleton<Passwords>();
        services.AddSingleton<OtpCodes>();
        services.AddSingleton<PhoneProtector>();
        services.AddScoped<IVerifiedNotificationPhone, VerifiedNotificationPhone>();
        services.AddScoped<IStaffEnrollment, StaffEnrollment>();
        services.AddScoped<IStaffPasswordReset, StaffPasswordReset>();
        services.AddSingleton<IFirstPlatformAdministrator, FirstPlatformAdministrator>();
        services.AddScoped<IStaffAccountDirectory, StaffAccountDirectory>();
        services.AddScoped<IPersonalAudience, PersonalAudience>();
        services.AddScoped<IPlatformStaffAccountDirectory, StaffAccountDirectory>();
        services.TryAddSingleton(_ => new DevConsole(Console.Out));
        services.TryAddSingleton<IOtpDelivery>(provider => provider.GetService<IOtpTransport>() is { } transport
            ? new ProtectedDelivery(provider.GetRequiredService<PhoneProtector>(), transport, provider.GetRequiredService<TimeProvider>())
            : DevProviders.ChooseOtpDelivery(
            provider.GetRequiredService<IConfiguration>(),
            provider.GetRequiredService<IHostEnvironment>(),
            provider.GetRequiredService<DevConsole>()));
        services.TryAddSingleton<ICaptchaVerifier>(provider => DevProviders.ChooseCaptcha(
            provider.GetRequiredService<IConfiguration>(),
            provider.GetRequiredService<IHostEnvironment>(),
            provider.GetRequiredService<TimeProvider>()));

        services.AddRateLimiter(options =>
        {
            options.AddPolicy(AuthenticationPolicy.RateLimitPolicy,
                http => PerMinute(http, AuthenticationPolicy.RequestsPerMinutePerAddress));
            // Where another verifier is in use the endpoint makes nothing, so there is nothing to limit.
            options.AddPolicy(AuthenticationPolicy.CaptchaRateLimitPolicy,
                http => http.RequestServices.GetRequiredService<ICaptchaVerifier>() is SumCaptcha
                    ? PerMinute(http, AuthenticationPolicy.CaptchasPerMinutePerAddress)
                    : RateLimitPartition.GetNoLimiter(string.Empty));
            options.OnRejected = async (context, _) =>
                await new ApiProblem(StatusCodes.Status429TooManyRequests).ExecuteAsync(context.HttpContext);
        });
        return services;
    }

    private static RateLimitPartition<string> PerMinute(HttpContext http, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(
            ClientPartition(http.Connection.RemoteIpAddress),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });

    /// <summary>
    /// One allowance per client. The host has already put the client's own address here for a trusted
    /// proxy. One IPv6 client controls at least a /64 and could otherwise use each address in it.
    /// </summary>
    internal static string ClientPartition(IPAddress? address)
    {
        if (address is null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? Convert.ToHexString(address.GetAddressBytes().AsSpan(0, 8))
            : address.ToString();
    }

    /// <summary>Throws if a Dev stand-in for SMS or CAPTCHA is switched on outside Development.</summary>
    public static void EnsureDevProvidersAreAllowed(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        DevProviders.EnsureAllowed(configuration, environment);
    }

    /// <summary>
    /// Maps sign-in, sign-out and the antiforgery token. Fails at startup if a Dev provider is
    /// switched on outside Development.
    /// </summary>
    public static IEndpointRouteBuilder MapIamEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        EnsureDevProvidersAreAllowed(
            app.ServiceProvider.GetRequiredService<IConfiguration>(),
            app.ServiceProvider.GetRequiredService<IHostEnvironment>());
        _ = app.ServiceProvider.GetRequiredService<IOtpDelivery>();
        _ = app.ServiceProvider.GetRequiredService<ICaptchaVerifier>();
        AuthEndpoints.Map(app);
        PlatformRoleGrantDirectory.Map(app);
        return app;
    }

    /// <summary>
    /// Applies the migrations of the tables this module owns. A null target means latest and
    /// "0" reverts them all. Modules this one depends on must be migrated first.
    /// </summary>
    public static Task MigrateIamSchemaAsync(
        string connectionString,
        string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(
            IamDbContext.Create(connectionString), targetMigration, cancellationToken);
}
