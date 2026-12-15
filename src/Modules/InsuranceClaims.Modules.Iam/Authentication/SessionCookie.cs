using System.Security.Claims;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Iam.Authentication;

/// <summary>
/// ASP.NET Core cookie authentication over the server-side session record (ADR-082, ADR-201). The
/// encrypted cookie carries only the session reference; claims are rebuilt from the record on every
/// request, so a revoked session or a changed account takes effect on the next one.
/// </summary>
internal static class SessionCookie
{
    internal const string Scheme = "InsuranceClaims.Session";
    internal const string PersonalScheme = "InsuranceClaims.PersonalSession";
    internal const string Selector = "InsuranceClaims.SessionSelector";
    internal const string Name = "__Host-ic_session";
    internal const string PersonalName = "__Host-ic_personal_session";

    private const string ReferenceClaim = "ic:session_reference";

    internal static ClaimsPrincipal TicketFor(string reference) =>
        new(new ClaimsIdentity([new Claim(ReferenceClaim, reference)], Scheme));

    internal static string SelectScheme(HttpContext http)
    {
        PathString path = http.Request.Path;
        if (path.StartsWithSegments("/api/auth/personal") || path.StartsWithSegments("/api/personal/cases")
            || path.StartsWithSegments("/api/personal/notifications"))
        {
            return PersonalScheme;
        }

        TenantRequestContext? tenant = http.Features.Get<TenantRequestContext>();
        return tenant is not null && (tenant.PathScoped
            || (http.Request.Cookies.ContainsKey(PersonalCookieName(tenant))
                && !path.StartsWithSegments("/api/auth/staff")
                && !path.StartsWithSegments("/api/auth/fresh-action")))
            ? PersonalScheme : Scheme;
    }

    internal static string PersonalCookieName(TenantRequestContext tenant) => $"{PersonalName}_{tenant.CookieSuffix}";

    internal static void Configure(CookieAuthenticationOptions options)
    {
        options.Cookie.Name = Name;
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.Path = "/";
        options.Cookie.IsEssential = true;
        // An outer bound only. The session record decides, with its own absolute and idle limits.
        options.ExpireTimeSpan = AuthenticationPolicy.OrganizationSessionLifetime;
        options.SlidingExpiration = false;
        options.Events.OnValidatePrincipal = ValidateAsync;
        // This is an API: answer with a status instead of redirecting to a page.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    }

    internal static void ConfigurePersonal(CookieAuthenticationOptions options)
    {
        Configure(options);
        options.Cookie.Name = PersonalName;
        options.ExpireTimeSpan = AuthenticationPolicy.PersonalSessionLifetime;
        options.CookieManager = new PersonalCookieManager();
    }

    private static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        bool personal = context.Scheme.Name == PersonalScheme;
        TenantRequestContext? tenant = context.HttpContext.Features.Get<TenantRequestContext>();
        string? reference = context.Principal?.FindFirstValue(ReferenceClaim);
        SessionIdentity? session = reference is null || (personal && tenant is null)
            ? null
            : await context.HttpContext.RequestServices.GetRequiredService<SessionService>()
                .ValidateAsync(reference, personal, tenant, context.HttpContext.RequestAborted);

        if (session is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(context.Scheme.Name);
            return;
        }

        // No name identifier claim: the antiforgery token is then bound to all of these, so a token
        // obtained in one session is refused in any other.
        List<Claim> claims =
        [
            new(SessionClaimTypes.SessionId, session.SessionId.ToString()),
            new(SessionClaimTypes.AccountId, session.AccountId.ToString()),
            new(SessionClaimTypes.AuthLevel, session.AuthLevel),
        ];
        if (session.MembershipId is Guid membershipId)
        {
            claims.Add(new(SessionClaimTypes.MembershipId, membershipId.ToString()));
        }

        if (session.PlatformGrantId is Guid platformGrantId)
        {
            claims.Add(new(SessionClaimTypes.PlatformGrantId, platformGrantId.ToString()));
        }

        context.ReplacePrincipal(new ClaimsPrincipal(new ClaimsIdentity(claims, context.Scheme.Name)));
    }

    private sealed class PersonalCookieManager : ICookieManager
    {
        private readonly ChunkingCookieManager cookies = new();

        public string? GetRequestCookie(HttpContext context, string key) =>
            context.Features.Get<TenantRequestContext>() is { } tenant
                ? cookies.GetRequestCookie(context, PersonalCookieName(tenant)) : null;

        public void AppendResponseCookie(HttpContext context, string key, string? value, CookieOptions options)
        {
            TenantRequestContext tenant = context.Features.Get<TenantRequestContext>()
                ?? throw new InvalidOperationException("A personal session requires a verified tenant.");
            cookies.AppendResponseCookie(context, PersonalCookieName(tenant), value, options);
        }

        public void DeleteCookie(HttpContext context, string key, CookieOptions options)
        {
            if (context.Features.Get<TenantRequestContext>() is { } tenant)
            {
                cookies.DeleteCookie(context, PersonalCookieName(tenant), options);
            }
        }
    }
}
