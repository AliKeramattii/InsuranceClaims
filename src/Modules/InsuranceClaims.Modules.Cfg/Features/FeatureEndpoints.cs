using System.Buffers.Text;
using System.Data;
using System.Security.Claims;
using System.Text.Json.Serialization;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Cfg.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using static InsuranceClaims.Modules.Iam.Contracts.PlatformFeatureActions;

namespace InsuranceClaims.Modules.Cfg.Features;

internal static class FeatureEndpoints
{
    private const int PageSize = 50;
    private static readonly string[] Registry =
        [InteractiveNeshanMap, SmsNotifications, ExcelReportExport, PdfReportExport, AdvancedDashboards];

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/platform/feature-flags/{organizationId:guid}")
            .RequireAuthorization(PlatformOrganizationAccess.Policy)
            .WithMetadata(new RequiresSessionMetadata());
        group.MapGet("", ListAsync).WithName("ListPlatformFeatureFlags");
        group.MapGet("/{feature}", GetAsync).WithName("GetPlatformFeatureFlag");
        group.MapGet("/{feature}/history", HistoryAsync).WithName("ListPlatformFeatureFlagHistory");
        group.MapPut("/{feature}", SetAsync).WithName("SetPlatformFeatureFlag");
    }

    private static async Task<IResult> ListAsync(Guid organizationId, HttpContext http, CfgDbContext database,
        IBrokerageTenantDirectory brokerages, IOptionalFeatureReadiness readiness, IDisclosureAudit audit, CancellationToken token)
    {
        Scope? scope = await ResolveAsync(organizationId, brokerages, token);
        if (scope is null) return Unavailable();
        List<FeatureView> items = [];
        foreach (string feature in Registry)
        {
            var current = await FeatureState.LatestAsync(database, organizationId, feature, token);
            items.Add(await ViewAsync(database, readiness, organizationId, feature, current, token));
        }

        await AuditReadAsync(http, audit, scope, "PlatformFeature.List", token);
        return Results.Ok(new { registryVersion = RegistryVersion, items });
    }

    private static async Task<IResult> GetAsync(Guid organizationId, string feature, HttpContext http, CfgDbContext database,
        IBrokerageTenantDirectory brokerages, IOptionalFeatureReadiness readiness, IDisclosureAudit audit, CancellationToken token)
    {
        Scope? scope = IsFeature(feature) ? await ResolveAsync(organizationId, brokerages, token) : null;
        if (scope is null) return Unavailable();
        FeatureRevision? current = await FeatureState.LatestAsync(database, organizationId, feature, token);
        var view = await ViewAsync(database, readiness, organizationId, feature, current, token);
        await AuditReadAsync(http, audit, scope, "PlatformFeature.Read", token);
        http.Response.Headers.ETag = Tag(current);
        return Results.Ok(view);
    }

    private static async Task<IResult> HistoryAsync(Guid organizationId, string feature, int? beforeVersion,
        HttpContext http, CfgDbContext database, IBrokerageTenantDirectory brokerages, IDisclosureAudit audit, CancellationToken token)
    {
        if (beforeVersion is < 1) return Invalid();
        Scope? scope = IsFeature(feature) ? await ResolveAsync(organizationId, brokerages, token) : null;
        if (scope is null) return Unavailable();
        var items = await database.FeatureRevisions.AsNoTracking().Where(x => x.ScopeId == organizationId
            && x.Feature == feature && (beforeVersion == null || x.Revision < beforeVersion))
            .OrderByDescending(x => x.Revision).Take(PageSize + 1)
            .Select(x => new { x.Revision, x.RegistryVersion, x.Enabled, x.PreviousValue, x.ActorAccountId,
                x.DecisionReference, x.Reason, x.EffectiveAt }).ToListAsync(token);
        await AuditReadAsync(http, audit, scope, "PlatformFeature.History", token);
        return Results.Ok(new { items = items.Take(PageSize), nextBeforeVersion = items.Count > PageSize
            ? items[PageSize - 1].Revision : (int?)null });
    }

    private static async Task<IResult> SetAsync(Guid organizationId, string feature, ChangeFeature input, HttpContext http,
        CfgDbContext database, IBrokerageTenantDirectory brokerages, IOptionalFeatureReadiness readiness,
        IFreshMfaEvidence fresh, IAuditTrail audit, TimeProvider clock, CancellationToken token)
    {
        Scope? scope = IsFeature(feature) ? await ResolveAsync(organizationId, brokerages, token) : null;
        if (scope is null) return Unavailable();
        if (input.DecisionReference == Guid.Empty || !IsReason(input.Reason)
            || (organizationId == Guid.Empty && !input.Enabled.HasValue)) return Invalid();
        if (http.Request.Headers.IfMatch.Count == 0) return new ApiProblem(StatusCodes.Status428PreconditionRequired);
        if (input.Enabled == true && !readiness.IsReady(feature))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "feature_prerequisites_unavailable");
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        FeatureRevision? current = await database.FeatureRevisions.FromSql($"""
            SELECT TOP (1) * FROM dbo.Cfg_FeatureRevision WITH (UPDLOCK, HOLDLOCK)
            WHERE ScopeId = {organizationId} AND Feature = {feature} ORDER BY Revision DESC
            """).AsNoTracking().SingleOrDefaultAsync(token);
        if (http.Request.Headers.IfMatch is not [{ } version] || version != Tag(current))
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed, "stale_version");
        }
        string operation = Prefix + feature;
        if (!await fresh.IsValidAsync(http, operation, token))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }

        var entry = new FeatureRevision
        {
            ScopeId = organizationId,
            Feature = feature,
            Revision = checked((current?.Revision ?? 0) + 1),
            PreviousValue = current?.Enabled ?? (organizationId == Guid.Empty ? false : null),
            Enabled = input.Enabled,
            ActorAccountId = Actor(http),
            DecisionReference = input.DecisionReference,
            Reason = input.Reason,
            EffectiveAt = clock.GetUtcNow(),
            RegistryVersion = RegistryVersion,
        };
        database.FeatureRevisions.Add(entry);
        await database.SaveChangesAsync(token);
        await audit.AppendAsync(transaction.GetDbTransaction(),
            new AuditEffect(operation, entry.ActorAccountId, scope.TenantId, null, "FeatureFlag", scope.OrganizationId)
            { AuditKind = "SecurityAdministration", ResourceVersion = Base64Url.EncodeToString(entry.RowVersion) }, token);
        await transaction.CommitAsync(token);

        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.ETag = Tag(entry);
        return Results.Ok(await ViewAsync(database, readiness, organizationId, feature, entry, token));
    }

    internal static bool IsReason(string? reason) => reason is "Rollout" or "Operational" or "Policy";

    private static async Task<FeatureView> ViewAsync(CfgDbContext database, IOptionalFeatureReadiness readiness,
        Guid scope, string feature, FeatureRevision? current, CancellationToken token)
    {
        bool ready = readiness.IsReady(feature);
        bool? platform = scope == Guid.Empty ? current?.Enabled
            : (await FeatureState.LatestAsync(database, Guid.Empty, feature, token))?.Enabled;
        bool? configured = scope == Guid.Empty ? platform ?? false : current?.Enabled;
        return new(feature, configured, FeatureState.Effective(ready, configured, platform), ready, current?.Revision ?? 0);
    }

    private static async Task<Scope?> ResolveAsync(Guid id, IBrokerageTenantDirectory brokerages, CancellationToken token) =>
        id == Guid.Empty ? new(id, null)
        : await brokerages.FindTenantAsync(id, token) is Guid tenant ? new(id, tenant) : null;

    private static async Task AuditReadAsync(HttpContext http, IDisclosureAudit audit, Scope scope, string action, CancellationToken token)
    {
        await audit.RecordDisclosureAsync(new AuditEffect(action, Actor(http), scope.TenantId, null,
            "FeatureFlag", scope.OrganizationId), token);
        http.Response.Headers.CacheControl = "no-store";
    }

    private static Guid Actor(HttpContext http) => Guid.Parse(http.User.FindFirstValue(SessionClaimTypes.AccountId)!);
    private static string Tag(FeatureRevision? current) => current is null ? "\"0\"" : $"\"{Base64Url.EncodeToString(current.RowVersion)}\"";
    private static ApiProblem Unavailable() => new(StatusCodes.Status404NotFound, "resource_unavailable");
    private static ApiProblem Invalid() => new(StatusCodes.Status400BadRequest, "invalid_request");

    private sealed record Scope(Guid OrganizationId, Guid? TenantId);
    private sealed record FeatureView(string Feature, bool? Configured, bool Effective, bool Ready, int Revision);
    private sealed record ChangeFeature([property: JsonRequired] bool? Enabled, Guid DecisionReference, string Reason);
}
