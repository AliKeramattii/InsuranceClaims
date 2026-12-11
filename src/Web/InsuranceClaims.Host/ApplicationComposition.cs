using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Host.Security;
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

namespace InsuranceClaims.Host;

/// <summary>The backend services and API pipeline, used by the host and by the integration tests.</summary>
internal static class ApplicationComposition
{
    internal static IServiceCollection AddInsuranceClaimsModules(this IServiceCollection services)
    {
        services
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
        services.AddModuleDbContext<OperationsDbContext>(OperationsDbContext.TablePrefix);
        services.AddApiAntiforgery();
        return services;
    }

    internal static void UseInsuranceClaimsApi(this WebApplication app)
    {
        app.UseExceptionHandler(errorApp =>
            errorApp.Run(context => Results.Problem(statusCode: StatusCodes.Status500InternalServerError)
                .ExecuteAsync(context)));
        app.UseApiStatusCodes();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseApiAntiforgery();
        app.UseAuthorization();
        app.UseAntiforgery();

        app.MapSetupEndpoints();
        app.MapIamEndpoints();
        app.MapCaseEndpoints();
    }
}
