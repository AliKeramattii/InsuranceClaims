using InsuranceClaims.Client;
using InsuranceClaims.Host;
using InsuranceClaims.Host.Components;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveWebAssemblyComponents();
builder.Services.AddInsuranceClaimsModules();

var app = builder.Build();
app.UseInsuranceClaimsApi();

// The UI itself is public; what it shows comes from the API, which checks every request.
app.MapStaticAssets().AllowAnonymous();
app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(ClientAssemblyMarker).Assembly)
    .AllowAnonymous();

app.Run();
