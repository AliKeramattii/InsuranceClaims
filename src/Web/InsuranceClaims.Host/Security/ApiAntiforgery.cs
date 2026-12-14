using InsuranceClaims.Host.Setup;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.AspNetCore.Antiforgery;

namespace InsuranceClaims.Host.Security;

/// <summary>
/// CSRF protection for the API (ADR-082). Every state-changing request needs the antiforgery cookie,
/// the matching token in a header, and, when the browser states an origin, our own. It applies to
/// all such requests by default, so a new endpoint is protected without doing anything. The sign-in
/// endpoints answer only over HTTPS.
/// </summary>
internal static class ApiAntiforgery
{
    internal const string CookieName = "__Host-ic_csrf";
    internal const string HeaderName = "X-CSRF-TOKEN";

    internal static IServiceCollection AddApiAntiforgery(this IServiceCollection services) =>
        services.AddSingleton<IAntiforgeryAdditionalDataProvider, TenantAntiforgeryData>().AddAntiforgery(options =>
        {
            options.HeaderName = HeaderName;
            options.Cookie = new AlwaysSecureCookie
            {
                Name = CookieName,
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Strict,
                Path = "/",
            };
        });

    internal static void UseApiAntiforgery(this WebApplication app) => app.Use(async (context, next) =>
    {
        // Passwords, codes and session cookies travel only encrypted.
        if (!context.Request.IsHttps && context.Request.Path.StartsWithSegments("/api/auth"))
        {
            await RefuseAsync(context, "https_required");
            return;
        }

        if (NeedsToken(context)
            && !(IsOwnOrigin(context.Request)
                && await context.RequestServices.GetRequiredService<IAntiforgery>()
                    .IsRequestValidAsync(context)))
        {
            await RefuseAsync(context, "antiforgery_rejected");
            return;
        }

        await next(context);
    });

    private static Task RefuseAsync(HttpContext context, string code) =>
        new ApiProblem(StatusCodes.Status400BadRequest, code).ExecuteAsync(context);

    private static bool NeedsToken(HttpContext context)
    {
        string method = context.Request.Method;
        if (!SetupEndpoints.IsApiPath(context.Request.Path)
            || HttpMethods.IsGet(method) || HttpMethods.IsHead(method)
            || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method))
        {
            return false;
        }

        // An anonymous request to an endpoint that refuses every anonymous request gets that 401.
        return context.User.Identity?.IsAuthenticated == true
            || context.GetEndpoint()?.Metadata.GetMetadata<RequiresSessionMetadata>() is null;
    }

    private static bool IsOwnOrigin(HttpRequest request) =>
        request.Headers.Origin.Count == 0
        || string.Equals(request.Headers.Origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase);

    private sealed class TenantAntiforgeryData(DeploymentPathBase pathBase) : IAntiforgeryAdditionalDataProvider
    {
        public string GetAdditionalData(HttpContext context)
        {
            string tenant = context.Features.Get<TenantRequestContext>()?.CookieSuffix ?? string.Empty;
            return pathBase.Value.HasValue ? $"{pathBase.Value.Value}|{tenant}" : tenant;
        }

        public bool ValidateAdditionalData(HttpContext context, string additionalData) =>
            string.Equals(GetAdditionalData(context), additionalData, StringComparison.Ordinal);
    }

    /// <summary>
    /// Always marked Secure. <see cref="CookieSecurePolicy.Always"/> would give the same cookie, but
    /// makes antiforgery throw on any plain-HTTP request, including the ordinary rendering of a page.
    /// </summary>
    private sealed class AlwaysSecureCookie : CookieBuilder
    {
        public override CookieOptions Build(HttpContext context, DateTimeOffset expiresFrom)
        {
            CookieOptions options = base.Build(context, expiresFrom);
            options.Secure = true;
            return options;
        }
    }
}
