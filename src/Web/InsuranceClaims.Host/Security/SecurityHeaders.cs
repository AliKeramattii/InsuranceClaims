using System.Buffers.Text;
using System.Security.Cryptography;

namespace InsuranceClaims.Host.Security;

/// <summary>
/// Headers every answer carries. The page loads only its own files (no network font or script), so
/// the policy names only the same origin; WebAssembly needs its one compile permission, and the brand
/// colours are set as style attributes on the page, so only style attributes may be inline.
/// </summary>
/// <remarks>
/// The framework writes one inline script into the page, the import map that names the fingerprinted
/// files; a browser does not load an import map from a file. The page therefore gives that script a
/// nonce made for this one answer, and the policy of the same answer allows that nonce and nothing else.
/// </remarks>
internal static class SecurityHeaders
{
    private const string PolicyStart = "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'";

    private const string PolicyEnd =
        "; style-src 'self'; style-src-attr 'unsafe-inline'; img-src 'self' data:; font-src 'self'; " +
        "connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    internal const string ContentSecurityPolicy = PolicyStart + PolicyEnd;

    internal static void UseInsuranceClaimsSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            SetFixedHeaders(context.Response.Headers);
            await next(context);
        });

    /// <summary>
    /// The nonce for the inline script the page is about to write. Sets the policy of this answer to
    /// allow it, so it must be called before the answer starts.
    /// </summary>
    internal static string AllowPageScript(HttpContext context)
    {
        // The URL-safe alphabet, so that the attribute holds the value exactly as the header does.
        string nonce = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
        var config = context.RequestServices.GetRequiredService<IConfiguration>();
        var origins = new[] { CaptchaFrame(config), Locations.NeshanAddressLookup.IsEnabled(config)
            ? Providers.Gateway.Origin(config["Neshan:FrameOrigin"]) : null }
            .OfType<Uri>().Where(x => !x.Host.Equals(context.Request.Host.Host, StringComparison.OrdinalIgnoreCase))
            .Select(x => x.GetLeftPart(UriPartial.Authority)).Distinct().ToArray();
        string frames = origins.Length == 0 ? "" : "; frame-src " + string.Join(" ", origins);
        context.Response.Headers.ContentSecurityPolicy = $"{PolicyStart} 'nonce-{nonce}'{PolicyEnd}{frames}";
        return nonce;
    }

    internal static Uri? CaptchaFrame(IConfiguration configuration) =>
        configuration.GetValue<bool>("Providers:Captcha:Enabled")
            ? Providers.Gateway.Origin(configuration["Providers:Captcha:FrameOrigin"]) : null;

    private static void SetFixedHeaders(IHeaderDictionary headers)
    {
        headers.ContentSecurityPolicy = ContentSecurityPolicy;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        headers.XFrameOptions = "DENY";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
    }
}
