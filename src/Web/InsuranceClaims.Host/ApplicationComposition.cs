using InsuranceClaims.Host.Bootstrap;
using InsuranceClaims.Host.Messaging;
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
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf;
using InsuranceClaims.Modules.Org;
using InsuranceClaims.Modules.Rpt;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
        services.AddScoped<IOperationLedger, OperationLedger>();
        services.TryAddSingleton<IOutboxPublisher, UnconfiguredOutboxPublisher>();
        services.AddScoped<OutboxDispatcher>();
        services.AddScoped<FirstAdminBootstrap>();
        services.AddApiAntiforgery();
        return services;
    }

    internal static void UseInsuranceClaimsApi(this WebApplication app)
    {
        // The exception goes to the log only; the answer carries the status, a code and the trace id.
        // A request the framework could not read keeps its own 4xx status.
        app.UseExceptionHandler(errorApp => errorApp.Run(context =>
        {
            int status = context.Features.Get<IExceptionHandlerFeature>()?.Error is BadHttpRequestException bad
                ? bad.StatusCode
                : StatusCodes.Status500InternalServerError;
            return new ApiProblem(status).ExecuteAsync(context);
        }));
        app.UseApiStatusCodes();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseApiAntiforgery();
        app.UseAuthorization();
        app.UseAntiforgery();

        app.MapSetupEndpoints();
        app.MapIamEndpoints();
        app.MapCaseEndpoints();
        app.MapDocEndpoints();
    }
}
