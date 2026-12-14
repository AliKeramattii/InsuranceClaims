using InsuranceClaims.Modules.Iam.Contracts;

namespace InsuranceClaims.Host.Security;

/// <summary>The mount point configured by deployment, before tenant routing or authentication.</summary>
internal sealed class DeploymentPathBase
{
    internal DeploymentPathBase(IConfiguration configuration)
    {
        string value = configuration["TenantRouting:PathBase"] ?? "";
        if (value.Length != 0 && (!value.StartsWith('/') || value[1..].Split('/').Any(segment =>
            segment is "" or "." or ".." || segment.Any(c =>
                !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')))))
        {
            throw new InvalidOperationException("TenantRouting:PathBase must be empty or a path such as /insuranceclaims.");
        }

        Value = new PathString(value);
    }

    internal PathString Value { get; }

    internal async Task InvokeAsync(HttpContext http, RequestDelegate next)
    {
        HttpRequest request = http.Request;
        if (!string.Equals(request.PathBase.Value ?? "", Value.Value, StringComparison.Ordinal))
        {
            if (request.PathBase.HasValue || !request.Path.StartsWithSegments(Value, StringComparison.Ordinal, out PathString remaining))
            {
                await new ApiProblem(StatusCodes.Status404NotFound, "deployment_path_unavailable").ExecuteAsync(http);
                return;
            }

            request.PathBase = Value;
            request.Path = remaining;
        }

        if (Value.HasValue)
        {
            // Existing API creation results use application-absolute paths, including persisted replays.
            http.Response.OnStarting(() =>
            {
                if (http.Response.Headers.Location is [{ } location] && location.StartsWith("/api/", StringComparison.Ordinal))
                {
                    http.Response.Headers.Location = Value.ToUriComponent() + location;
                }

                return Task.CompletedTask;
            });
        }

        await next(http);
    }
}
