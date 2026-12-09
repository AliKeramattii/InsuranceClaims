using InsuranceClaims.Client;
using InsuranceClaims.Host.Components;
using InsuranceClaims.Host.Setup;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveWebAssemblyComponents();

var app = builder.Build();
app.UseExceptionHandler(errorApp =>
    errorApp.Run(context => Results.Problem(statusCode: StatusCodes.Status500InternalServerError)
        .ExecuteAsync(context)));
app.UseApiStatusCodes();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapSetupEndpoints();
app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(ClientAssemblyMarker).Assembly);

app.Run();
