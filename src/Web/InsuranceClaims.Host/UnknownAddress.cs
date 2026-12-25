using InsuranceClaims.Client.Pages;
using Microsoft.AspNetCore.Components.Endpoints;

namespace InsuranceClaims.Host;

/// <summary>
/// An address typed into the browser that no endpoint has. It gets the interface with status 404, and the
/// router there shows the not-found page. The page is public and holds nothing: whether a record exists is
/// still told only by the API. Everything that is not a person opening a page keeps the deny-by-default
/// answer: API and health addresses, files, and requests that do not ask for a page.
/// </summary>
internal static class UnknownAddress
{
    internal static void UseNotFoundPage(this WebApplication app)
    {
        Endpoint? page = null;
        app.Use((http, next) =>
        {
            if (http.GetEndpoint() is null && AsksForPage(http.Request))
            {
                page ??= http.RequestServices.GetRequiredService<EndpointDataSource>().Endpoints.FirstOrDefault(
                    x => x.Metadata.GetMetadata<ComponentTypeMetadata>()?.Type == typeof(NotFound));
                if (page is not null)
                {
                    http.SetEndpoint(page);
                    // Set at the last moment: the renderer leaves out the body of an answer that is a 404 already.
                    http.Response.OnStarting(() =>
                    {
                        http.Response.StatusCode = StatusCodes.Status404NotFound;
                        return Task.CompletedTask;
                    });
                }
            }

            return next(http);
        });
    }

    private static bool AsksForPage(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method)
            || !request.GetTypedHeaders().Accept.Any(x => x.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        // A brokerage's own address has its API one level down: /b/{key}/api/...
        string[] parts = (request.Path.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && !Path.HasExtension(parts[^1])
            && !parts.Any(x => x.Equals("api", StringComparison.OrdinalIgnoreCase) || x.StartsWith('_'))
            && !parts[0].Equals("health", StringComparison.OrdinalIgnoreCase);
    }
}
