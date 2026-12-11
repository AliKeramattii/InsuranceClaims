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
    internal const string Name = "__Host-ic_session";

    private const string ReferenceClaim = "ic:session_reference";

    internal static ClaimsPrincipal TicketFor(string reference) =>
        new(new ClaimsIdentity([new Claim(ReferenceClaim, reference)], Scheme));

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

    private static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        string? reference = context.Principal?.FindFirstValue(ReferenceClaim);
        SessionIdentity? session = reference is null
            ? null
            : await context.HttpContext.RequestServices.GetRequiredService<SessionService>()
                .ValidateAsync(reference, context.HttpContext.RequestAborted);

        if (session is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(Scheme);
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

        context.ReplacePrincipal(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme)));
    }
}
