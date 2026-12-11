using InsuranceClaims.Client;
using InsuranceClaims.Host;
using InsuranceClaims.Host.Components;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveWebAssemblyComponents();
builder.Services.AddInsuranceClaimsModules();

var app = builder.Build();
app.UseInsuranceClaimsApi();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(ClientAssemblyMarker).Assembly);

app.Run();
