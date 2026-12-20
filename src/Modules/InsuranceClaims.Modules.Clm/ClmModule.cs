using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Api;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Clm;

/// <summary>
/// Composition entry point of the module that owns claim requests, amounts, allocations, payments and discrepancies.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class ClmModule
{
    public static IServiceCollection AddClmModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<ClmDbContext>(ClmDbContext.TablePrefix);
        services.AddScoped<ICaseClosureCheck, ClaimClosureCheck>();
        services.AddScoped<IClaimAudience, ClaimAudience>();
        services.AddScoped<ICaseClosureFinancialSnapshot, ClaimClosureCheck>();
        services.AddKeyedScoped<ICaseDuplicateCheck, ClaimClosureCheck>(CaseDuplicateDependency.Claim);
        services.AddKeyedScoped<IOperationalReportSource, ReferralOperationalReport>(OperationalReportKind.Referrals);
        services.AddKeyedScoped<IOperationalReportSource, PaymentOperationalReport>(OperationalReportKind.Payments);
        return services;
    }

    public static IEndpointRouteBuilder MapClmEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ClaimDraftEndpoints.Map(endpoints);
        PaymentDiscrepancyQueueEndpoints.Map(endpoints);
        InsurerReferralEndpoints.Map(endpoints);
        return endpoints;
    }

    public static Task MigrateClmSchemaAsync(string connectionString, string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(ClmDbContext.Create(connectionString), targetMigration, cancellationToken);
}
