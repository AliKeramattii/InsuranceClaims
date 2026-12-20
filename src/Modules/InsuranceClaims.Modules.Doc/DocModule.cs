using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Doc.Api;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Doc.Files;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace InsuranceClaims.Modules.Doc;

/// <summary>
/// Composition entry point of the module that owns documents, versions, metadata and delivery control.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class DocModule
{
    public static IServiceCollection AddDocModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<DocDbContext>(DocDbContext.TablePrefix);
        services.AddScoped<IAssessmentFiles, AssessmentFiles>();
        services.AddScoped<IRequestAudience, RequestAudience>();
        services.AddScoped<ICaseDocumentVersions, CaseDocumentVersions>();
        services.AddScoped<ICaseClosureCheck, DocumentClosureCheck>();
        services.TryAddSingleton<IPrivateFileStore>(provider => DevFileProviders.ChooseStore(
            provider.GetRequiredService<IConfiguration>(),
            provider.GetRequiredService<IHostEnvironment>()));
        services.TryAddSingleton<IFileScanner>(provider => DevFileProviders.ChooseScanner(
            provider.GetRequiredService<IConfiguration>(),
            provider.GetRequiredService<IHostEnvironment>()));
        return services;
    }

    /// <summary>Throws if a Dev stand-in for file storage or scanning is switched on outside Development.</summary>
    public static void EnsureDevProvidersAreAllowed(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        DevFileProviders.EnsureAllowed(configuration, environment);
    }

    /// <summary>
    /// Maps the private attachments of a case. Fails at startup if a Dev provider is switched on
    /// outside Development.
    /// </summary>
    public static IEndpointRouteBuilder MapDocEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        EnsureDevProvidersAreAllowed(
            endpoints.ServiceProvider.GetRequiredService<IConfiguration>(),
            endpoints.ServiceProvider.GetRequiredService<IHostEnvironment>());
        _ = endpoints.ServiceProvider.GetRequiredService<IPrivateFileStore>();
        _ = endpoints.ServiceProvider.GetRequiredService<IFileScanner>();
        AttachmentEndpoints.Map(
            endpoints.MapGroup("/api/cases/{caseId:guid}/attachments").RequireTenantContext());
        AttachmentEndpoints.MapForAssessor(
            endpoints.MapGroup("/api/assignments/{assignmentId:guid}/attachments").RequireTenantContext());
        DocumentRequestEndpoints.MapAssignment(
            endpoints.MapGroup("/api/assignments/{assignmentId:guid}/document-requests").RequireTenantContext());
        DocumentRequestEndpoints.Map(
            endpoints.MapGroup("/api/cases/{caseId:guid}/document-requests").RequireTenantContext());
        DocumentRequestEndpoints.MapPersonal(endpoints.MapGroup("/api/personal/cases/{caseId:guid}/document-requests"));
        return endpoints;
    }

    /// <summary>
    /// Applies the migrations of the tables this module owns. A null target means latest and
    /// "0" reverts them all. Modules this one depends on must be migrated first.
    /// </summary>
    public static Task MigrateDocSchemaAsync(
        string connectionString,
        string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(
            DocDbContext.Create(connectionString), targetMigration, cancellationToken);
}
