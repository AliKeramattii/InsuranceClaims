using InsuranceClaims.Client;
using InsuranceClaims.Host.Components;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Host.Setup;
using InsuranceClaims.Modules.Asm;
using InsuranceClaims.Modules.Aud;
using InsuranceClaims.Modules.Case;
using InsuranceClaims.Modules.Cfg;
using InsuranceClaims.Modules.Clm;
using InsuranceClaims.Modules.Doc;
using InsuranceClaims.Modules.Iam;
using InsuranceClaims.Modules.Ntf;
using InsuranceClaims.Modules.Org;
using InsuranceClaims.Modules.Rpt;
using InsuranceClaims.Shared.Persistence;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveWebAssemblyComponents();
builder.Services
    .AddIamModule()
    .AddOrgModule()
    .AddCaseModule()
    .AddAsmModule()
    .AddDocModule()
    .AddClmModule()
    .AddCfgModule()
    .AddNtfModule()
    .AddAudModule()
    .AddRptModule();
builder.Services.AddModuleDbContext<OperationsDbContext>(OperationsDbContext.TablePrefix);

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
