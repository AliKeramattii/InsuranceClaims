using InsuranceClaims.Modules.Asm.Api;
using InsuranceClaims.Modules.Asm.Assignments;
using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Asm;

/// <summary>
/// Composition entry point of the module that owns assessment turns, assignments and reports.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class AsmModule
{
    public static IServiceCollection AddAsmModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<AsmDbContext>(AsmDbContext.TablePrefix);
        services.AddScoped<IAssignmentAccess, AssignmentAccess>();
        services.AddScoped<IAssessmentNotices, AssessmentNotices>();
        services.AddScoped<IApprovedAssessmentReports, ApprovedAssessmentReports>();
        services.AddScoped<ICaseClosureCheck, AssessmentClosureCheck>();
        services.AddKeyedScoped<ICaseDuplicateCheck, AssessmentClosureCheck>(CaseDuplicateDependency.Assessment);
        services.AddKeyedScoped<IOperationalReportSource, AssessmentOperationalReport>(OperationalReportKind.Assessments);
        return services;
    }

    /// <summary>Maps the assessment API. Every endpoint is limited to the tenant of the session.</summary>
    public static IEndpointRouteBuilder MapAsmEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        AssessmentEndpoints.Map(endpoints);
        return endpoints;
    }

    /// <summary>
    /// Applies the migrations of the tables this module owns. A null target means latest and
    /// "0" reverts them all. Modules this one depends on must be migrated first.
    /// </summary>
    public static Task MigrateAsmSchemaAsync(
        string connectionString,
        string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(
            AsmDbContext.Create(connectionString), targetMigration, cancellationToken);
}
