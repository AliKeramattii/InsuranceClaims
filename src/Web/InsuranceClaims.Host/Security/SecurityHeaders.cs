using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace InsuranceClaims.Host.Security;

/// <summary>
/// Headers every answer carries. The page loads only its own files (no network font or script), so
/// the policy names only the same origin; WebAssembly needs its one compile permission, and the brand
/// colours are set as style attributes on the page, so only style attributes may be inline.
/// </summary>
/// <remarks>
/// The framework writes one inline script into the page, the import map that names the fingerprinted
/// files, and gives it no nonce. The host therefore holds the small page back, hashes exactly the inline
/// scripts it wrote itself and allows those hashes, and nothing else, for that one answer.
/// </remarks>
internal static partial class SecurityHeaders
{
    private const string PolicyStart = "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'";

    private const string PolicyEnd =
        "; style-src 'self'; style-src-attr 'unsafe-inline'; img-src 'self' data:; font-src 'self'; " +
        "connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    internal const string ContentSecurityPolicy = PolicyStart + PolicyEnd;

    [GeneratedRegex(@"<script(?![^>]*\ssrc\s*=)[^>]*>(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex InlineScript();

    internal static void UseInsuranceClaimsSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            SetFixedHeaders(context.Response.Headers);
            if (!IsPageRequest(context.Request))
            {
                await next(context);
                return;
            }

            Stream original = context.Response.Body;
            await using MemoryStream held = new();
            context.Response.Body = held;
            try
            {
                await next(context);
            }
            finally
            {
                context.Response.Body = original;
            }

            bool page = context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true;
            if (page && held.Length > 0)
            {
                string html = Encoding.UTF8.GetString(held.GetBuffer(), 0, (int)held.Length);
                string hashes = string.Concat(InlineScript().Matches(html)
                    .Select(x => $" 'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(x.Groups[1].Value)))}'"));
                context.Response.Headers.ContentSecurityPolicy = PolicyStart + hashes + PolicyEnd;
            }

            if (held.Length > 0)
            {
                context.Response.ContentLength = held.Length;
                held.Position = 0;
                await held.CopyToAsync(original, context.RequestAborted);
            }
        });

    // Only a browser navigation asks for a page; files, downloads and the API are passed through unheld.
    private static bool IsPageRequest(HttpRequest request) =>
        HttpMethods.IsGet(request.Method)
        && !request.Path.StartsWithSegments("/api")
        && request.Headers.Accept.Any(x => x?.Contains("text/html", StringComparison.OrdinalIgnoreCase) == true);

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
