using InsuranceClaims.Modules.Rpt.Api;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Rpt;

/// <summary>
/// Composition entry point of the module that owns read models, search, reports and exports.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class RptModule
{
    public static IServiceCollection AddRptModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services;
    }

    public static IEndpointRouteBuilder MapRptEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        OperationalReportEndpoints.Map(endpoints);
        return endpoints;
    }
}
