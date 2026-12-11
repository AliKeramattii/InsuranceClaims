using InsuranceClaims.Modules.Iam.Contracts;

namespace InsuranceClaims.Host.Setup;

internal static class SetupEndpoints
{
    internal static bool IsApiPath(PathString path) => path.StartsWithSegments("/api");

    internal static void UseApiStatusCodes(this WebApplication app)
    {
        app.UseWhen(context => IsApiPath(context.Request.Path), api =>
        {
            api.UseStatusCodePages(status =>
            {
                HttpContext context = status.HttpContext;
                return new ApiProblem(context.Response.StatusCode).ExecuteAsync(context);
            });
        });
    }

    internal static void MapSetupEndpoints(this WebApplication app)
    {
        app.MapGet("/api/setup/status", () => TypedResults.Ok(new SetupStatusDto("ready")))
            .WithName("GetSetupStatus")
            .AllowAnonymous();
    }

    private sealed record SetupStatusDto(string Status);
}
