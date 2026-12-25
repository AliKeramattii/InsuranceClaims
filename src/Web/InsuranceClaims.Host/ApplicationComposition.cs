using System.Threading.RateLimiting;
using InsuranceClaims.Client;
using InsuranceClaims.Host.Branding;
using InsuranceClaims.Host.Bootstrap;
using InsuranceClaims.Host.Components;
using InsuranceClaims.Host.Locations;
using InsuranceClaims.Host.Messaging;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Host.Security;
using InsuranceClaims.Host.Setup;
using InsuranceClaims.Modules.Asm;
using InsuranceClaims.Modules.Aud;
using InsuranceClaims.Modules.Case;
using InsuranceClaims.Modules.Case.Contracts;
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
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InsuranceClaims.Host;

/// <summary>The backend services and API pipeline, used by the host and by the integration tests.</summary>
internal static class ApplicationComposition
{
    internal static IServiceCollection AddInsuranceClaimsModules(this IServiceCollection services, IConfiguration? configuration = null)
    {
        if (configuration != null) Providers.ProviderSetup.Add(services, configuration);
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
        services.AddScoped<Modules.Rpt.Contracts.IReportFeatures, ReportFeatures>();
        services.AddScoped<IOperationLedger, OperationLedger>();
        services.TryAddSingleton<IOutboxPublisher, UnconfiguredOutboxPublisher>();
        services.AddScoped<OutboxDispatcher>();
        foreach (string type in new[] { "AssessmentOffer.Created", "Assignment.Created", "Report.Submitted", "Report.CorrectionRequested",
            "ClaimResponseRecorded", "ExternalPaymentRecorded", "ExternalPaymentReported", "ExternalPaymentHeld",
            "ExternalPaymentCorrected", "ExternalPaymentVoided" })
            services.AddScoped<Modules.Ntf.Contracts.IInAppNotificationPolicy>(sp => new StaffNoticePolicy(type, sp));
        foreach (string type in new[] { "DocumentRequest.Created", "DocumentResponse.Reviewed", "Case.Closed", "Case.Registered" })
            services.AddScoped<Modules.Ntf.Contracts.IInAppNotificationPolicy>(sp => new PersonalNoticePolicy(type, sp));
        services.AddHostedService<OutboxDispatchWorker>();
        services.AddHealthChecks().AddCheck<ProviderReadinessCheck>("provider-configuration");
        services.AddSingleton<SafeApiExceptionHandler>();
        services.AddScoped<FirstAdminBootstrap>();
        services.AddScoped<InsuranceClaims.Modules.Ntf.Contracts.IOptionalNotificationPolicy, OptionalNotificationPolicy>();
        services.AddScoped<StaffPasswordResetCommand>();
        services.AddApiAntiforgery();
        services.AddSingleton(provider => new DeploymentPathBase(provider.GetRequiredService<IConfiguration>()));
        services.AddSingleton(provider => new TenantRequestRouting(provider.GetRequiredService<IConfiguration>()));
        services.AddSingleton<ITenantDomainReservations>(provider => provider.GetRequiredService<TenantRequestRouting>());
        services.AddScoped<BrandCatalog>();
        services.AddScoped<IOrganizationBrandSource>(x => x.GetRequiredService<BrandCatalog>());
        services.AddSingleton<NeshanRequestBudget>();
        services.AddHttpClient<ICaseAddressLookup, NeshanAddressLookup>(client =>
        {
            client.BaseAddress = new Uri("https://api.neshan.org");
            client.Timeout = TimeSpan.FromSeconds(5);
            client.MaxResponseContentBufferSize = 256 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
        }).RemoveAllLoggers();
        services.AddRateLimiter(options => options.AddPolicy("case-address-lookup", http =>
            RateLimitPartition.GetFixedWindowLimiter(http.User.FindFirst(SessionClaimTypes.AccountId)?.Value
                ?? http.Connection.RemoteIpAddress?.ToString() ?? string.Empty,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                })));
        return services;
    }

    internal static void AddInsuranceClaimsUi(this IServiceCollection services) =>
        services.AddRazorComponents().AddInteractiveWebAssemblyComponents();

    /// <summary>
    /// The interface and its files. They are public; what the interface shows comes from the API,
    /// which checks every request. Both are mapped in one group of their own: Blazor adds an endpoint
    /// for the list of those files, which only a group can make public (without it nothing starts in
    /// the browser), and which exists only when the files are mapped beside the components.
    /// </summary>
    internal static void MapInsuranceClaimsUi(this WebApplication app)
    {
        RouteGroupBuilder ui = app.MapGroup(string.Empty).AllowAnonymous();
        ui.MapStaticAssets();
        ui.MapRazorComponents<App>()
            .AddInteractiveWebAssemblyRenderMode()
            .AddAdditionalAssemblies(typeof(ClientAssemblyMarker).Assembly);
    }

    internal static void UseInsuranceClaimsApi(this WebApplication app)
    {
        app.UseInsuranceClaimsSecurityHeaders();
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            ExceptionHandler = app.Services.GetRequiredService<SafeApiExceptionHandler>().HandleAsync,
            SuppressDiagnosticsCallback = _ => true,
        });
        var pathBase = app.Services.GetRequiredService<DeploymentPathBase>();
        app.Use(pathBase.InvokeAsync);
        var tenantRouting = app.Services.GetRequiredService<TenantRequestRouting>();
        app.Use(tenantRouting.InvokeAsync);
        app.UseApiStatusCodes();
        app.UseRouting();
        app.UseNotFoundPage();
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseApiAntiforgery();
        app.UseAuthorization();
        app.UseAntiforgery();

        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
            .WithMetadata(new HttpMethodMetadata([HttpMethods.Get])).WithName("CheckLiveness").AllowAnonymous();
        app.MapHealthChecks("/health/ready")
            .WithMetadata(new HttpMethodMetadata([HttpMethods.Get])).WithName("CheckReadiness").AllowAnonymous();
        app.MapSetupEndpoints();
        app.MapGet("/api/platform/providers", Providers.ProviderStatus.ReadAsync)
            .RequireAuthorization(PlatformOrganizationAccess.Policy).WithMetadata(new RequiresSessionMetadata())
            .WithName("GetPlatformProviders");
        app.MapIamEndpoints();
        app.MapOrgEndpoints();
        app.MapCaseEndpoints();
        app.MapDocEndpoints();
        app.MapAsmEndpoints();
        app.MapClmEndpoints();
        app.MapCfgEndpoints();
        app.MapNtfEndpoints();
        app.MapRptEndpoints();
    }
}
