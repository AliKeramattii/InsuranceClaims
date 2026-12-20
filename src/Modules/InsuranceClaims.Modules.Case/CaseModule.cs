using InsuranceClaims.Modules.Case.Api;
using InsuranceClaims.Modules.Case.Cases;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Case;

/// <summary>
/// Composition entry point of the module that owns case ownership and the case lifecycle.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class CaseModule
{
    public static IServiceCollection AddCaseModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<CaseDbContext>(CaseDbContext.TablePrefix);
        services.AddScoped<ICaseDirectory, CaseDirectory>();
        services.AddScoped<IPersonalCaseAccess, PersonalCaseAccess>();
        services.AddScoped<ICaseAudience, CaseAudience>();
        services.AddKeyedScoped<IOperationalReportSource, CaseOperationalReport>(OperationalReportKind.Cases);
        return services;
    }

    /// <summary>Maps the case API. Every endpoint is limited to the tenant of the session.</summary>
    public static IEndpointRouteBuilder MapCaseEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        CaseEndpoints.Map(endpoints.MapGroup("/api/cases").RequireTenantContext());
        PersonalCaseEndpoints.Map(endpoints);
        CaseEndpoints.MapIntake(endpoints);
        return endpoints;
    }

    /// <summary>
    /// Applies the migrations of the tables this module owns. A null target means latest and
    /// "0" reverts them all. Modules this one depends on must be migrated first.
    /// </summary>
    public static Task MigrateCaseSchemaAsync(
        string connectionString,
        string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(
            CaseDbContext.Create(connectionString), targetMigration, cancellationToken);
}
