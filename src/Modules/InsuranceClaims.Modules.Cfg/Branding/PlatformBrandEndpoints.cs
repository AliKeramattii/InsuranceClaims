using System.Security.Claims;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Cfg.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static InsuranceClaims.Modules.Cfg.Branding.BrandEndpoints;

namespace InsuranceClaims.Modules.Cfg.Branding;

internal static class PlatformBrandEndpoints
{
    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup(PlatformOrganizationAccess.Route + "/{organizationId:guid}/brand")
            .RequireAuthorization(PlatformOrganizationAccess.Policy)
            .WithMetadata(new RequiresSessionMetadata());
        group.MapGet("", (Guid organizationId, HttpContext http, CancellationToken token) =>
            ReadAsync(organizationId, null, history: false, http, token)).WithName("GetPlatformOrganizationBrand");
        group.MapGet("history", (Guid organizationId, int? beforeVersion, HttpContext http, CancellationToken token) =>
            ReadAsync(organizationId, beforeVersion, history: true, http, token)).WithName("GetPlatformOrganizationBrandHistory");
        group.MapPut("draft", (Guid organizationId, BrandColors colors, HttpContext http, CancellationToken token) =>
            ChangeAsync(organizationId, BrandAction.SaveDraft, colors, null, http, token)).WithName("SavePlatformOrganizationBrandDraft");
        group.MapPost("preview", (Guid organizationId, HttpContext http, CancellationToken token) =>
            ChangeAsync(organizationId, BrandAction.Preview, null, null, http, token)).WithName("PreviewPlatformOrganizationBrand");
        group.MapPost("publish", (Guid organizationId, HttpContext http, CancellationToken token) =>
            ChangeAsync(organizationId, BrandAction.Publish, null, null, http, token)).WithName("PublishPlatformOrganizationBrand");
        group.MapPost("rollback/{version:int}", (Guid organizationId, int version, HttpContext http, CancellationToken token) =>
            ChangeAsync(organizationId, BrandAction.Rollback, null, version, http, token)).WithName("RollbackPlatformOrganizationBrand");
        group.MapPost("reset", (Guid organizationId, HttpContext http, CancellationToken token) =>
            ChangeAsync(organizationId, BrandAction.Reset, null, null, http, token)).WithName("ResetPlatformOrganizationBrand");
    }

    private static async Task<IResult> ReadAsync(Guid organizationId, int? beforeVersion, bool history,
        HttpContext http, CancellationToken token)
    {
        Guid? tenantId = await FindTenantAsync(organizationId, http, token);
        if (tenantId is null)
        {
            return Unavailable();
        }

        await using CfgDbContext database = CreateDatabase(http, tenantId.Value);
        IResult result = history
            ? await HistoryAsync(beforeVersion, http, database, token)
            : await GetAsync(http, database, token);
        if (result is not ApiProblem)
        {
            string action = PlatformOrganizationAccess.BrandPrefix + (history ? "History" : "Read");
            await http.RequestServices.GetRequiredService<IDisclosureAudit>().RecordDisclosureAsync(
                new AuditEffect(action, AccountOf(http), tenantId, null, "Brand", tenantId.Value), token);
        }
        return result;
    }

    private static async Task<IResult> ChangeAsync(Guid organizationId, BrandAction action, BrandColors? colors,
        int? restoredVersion, HttpContext http, CancellationToken token)
    {
        Guid? tenantId = await FindTenantAsync(organizationId, http, token);
        if (tenantId is null)
        {
            return Unavailable();
        }
        if (colors is not null && ValidateColors(colors) is { } invalid)
        {
            return invalid;
        }

        IServiceProvider services = http.RequestServices;
        await using CfgDbContext database = CreateDatabase(http, tenantId.Value);
        return await BrandEndpoints.ChangeAsync(action, colors, restoredVersion, http, database,
            new BrandActor(AccountOf(http), tenantId.Value, organizationId), services.GetRequiredService<IAuditTrail>(),
            services.GetRequiredService<TimeProvider>(), token, services.GetRequiredService<IFreshMfaEvidence>());
    }

    private static Task<Guid?> FindTenantAsync(Guid organizationId, HttpContext http, CancellationToken token) =>
        http.RequestServices.GetRequiredService<IBrokerageTenantDirectory>().FindTenantAsync(organizationId, token);

    private static CfgDbContext CreateDatabase(HttpContext http, Guid tenantId) =>
        CfgDbContext.ForBrandTenant(http.RequestServices.GetRequiredService<DbContextOptions<CfgDbContext>>(), tenantId);

    private static Guid AccountOf(HttpContext http) => Guid.Parse(http.User.FindFirstValue(SessionClaimTypes.AccountId)!);
    private static ApiProblem Unavailable() => new(StatusCodes.Status404NotFound, "resource_unavailable");
}
