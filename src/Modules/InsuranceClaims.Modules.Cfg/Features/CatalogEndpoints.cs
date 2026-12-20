using System.Buffers.Text;
using System.Data;
using System.Security.Claims;
using InsuranceClaims.Modules.Cfg.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Cfg.Features;

internal static class CatalogEndpoints
{
    // Stable codes already used in CaseLabels, CaseEndpoints and cases.json.
    internal static string[] Known(string catalog) => catalog switch
    {
        "AccidentKind" => ["TwoVehicle", "SingleVehicle", "Pedestrian", "FixedObject", "ThirdPartyProperty"],
        "LossKind" => ["Financial", "Bodily", "Both"],
        _ => [],
    };

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var central = endpoints.MapGroup("/api/platform/catalogs/{organizationId:guid}/{catalog}")
            .RequireAuthorization(PlatformOrganizationAccess.Policy).WithMetadata(new RequiresSessionMetadata());
        central.MapGet("", ReadAsync).WithName("GetCentralCatalog");
        central.MapPut("", WriteAsync).WithName("PublishCentralCatalog");
        var local = endpoints.MapGroup("/api/organization/catalogs/{catalog}").RequireTenantContext();
        local.MapGet("", ReadAsync).WithName("GetBrokerageCatalog").RequirePermission(TenantOperations.SelectCatalog);
        local.MapPut("", WriteAsync).WithName("SelectBrokerageCatalog").RequirePermission(TenantOperations.SelectCatalog);
    }

    private static Guid? Scope(HttpContext http, ICurrentTenant tenant) =>
        http.Request.RouteValues.TryGetValue("organizationId", out var raw)
            ? Guid.TryParse(raw?.ToString(), out var id) && id == Guid.Empty ? id : null
            : tenant.Context?.TenantId;

    private static async Task<IResult> ReadAsync(string catalog, HttpContext http, CfgDbContext database,
        ICurrentTenant tenant, IDisclosureAudit audit, TimeProvider clock, CancellationToken token)
    {
        if (Scope(http, tenant) is not Guid scope || Known(catalog).Length == 0) return new ApiProblem(404);
        var history = await HistoryAsync(database, catalog, scope, token);
        await audit.RecordDisclosureAsync(new AuditEffect("Catalog.Read", Actor(http), tenant.Context?.TenantId,
            tenant.Context?.OrganizationId, "Catalog", scope), token);
        return View(http, catalog, scope, history, clock.GetUtcNow());
    }

    private static async Task<IResult> WriteAsync(string catalog, Change body, HttpContext http,
        CfgDbContext database, ICurrentTenant tenant, IFreshMfaEvidence fresh, IAuditTrail audit, TimeProvider clock,
        CancellationToken token)
    {
        if (Scope(http, tenant) is not Guid scope || Known(catalog).Length == 0) return new ApiProblem(404);
        bool publish = scope == Guid.Empty;
        if (http.Request.Headers.IfMatch.Count == 0) return new ApiProblem(428);
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        // Take the central lock first for both publication and selection.
        await database.CatalogRevisions.FromSql($"""
            SELECT * FROM dbo.Cfg_CatalogRevision WITH (UPDLOCK, HOLDLOCK)
            WHERE ScopeId = {Guid.Empty} AND Catalog = {catalog}
            """).AsNoTracking().ToListAsync(token);
        var history = await HistoryAsync(database, catalog, scope, token);
        var last = history.FirstOrDefault(x => x.ScopeId == scope);
        if (http.Request.Headers.IfMatch is not [{ } tag] || tag != Tag(last)) return new ApiProblem(412, "stale_version");
        var now = clock.GetUtcNow();
        var active = Active(history, now);
        if (!publish && (active is null || body.Publication != active.Revision))
            return new ApiProblem(409, "catalog_publication_changed");
        string[] allowed = publish ? Known(catalog) : Codes(active!);
        if (!Valid(body.Codes, allowed) || (!publish && body.EffectiveFrom != null)
            || (publish && body.Publication != null))
            return new ApiProblem(400, "invalid_request");
        DateTimeOffset start = body.EffectiveFrom?.ToUniversalTime() ?? now;
        if (start < now || (last != null && start <= last.EffectiveFrom))
            return new ApiProblem(409, "catalog_effective_date_invalid");
        string operation = publish ? "Catalog.Publish." + catalog : TenantOperations.SelectCatalog.Code;
        if (publish && !await fresh.IsValidAsync(http, operation, token)) return new ApiProblem(403, "fresh_mfa_required");
        int next = (last?.Revision ?? 0) + 1;
        var row = new CatalogRevision
        {
            ScopeId = scope, Catalog = catalog, Revision = next, Publication = publish ? next : active!.Revision,
            EffectiveFrom = start, RecordedAt = now, ActorAccountId = Actor(http),
            Codes = string.Join(',', allowed.Where(x => body.Codes!.Contains(x))),
        };
        database.CatalogRevisions.Add(row);
        await database.SaveChangesAsync(token);
        await audit.AppendAsync(transaction.GetDbTransaction(), new AuditEffect(operation, row.ActorAccountId,
            tenant.Context?.TenantId, tenant.Context?.OrganizationId, "Catalog", scope)
        {
            AuditKind = "SecurityAdministration", ResourceVersion = Base64Url.EncodeToString(row.RowVersion),
        }, token);
        await transaction.CommitAsync(token);
        history.Insert(0, row);
        return View(http, catalog, scope, history, now);
    }

    internal static bool Valid(string[]? codes, string[] allowed) =>
        codes is { Length: > 0 } && codes.Length <= allowed.Length && codes.Distinct().Count() == codes.Length
        && codes.All(x => allowed.Contains(x, StringComparer.Ordinal));

    private static Task<List<CatalogRevision>> HistoryAsync(CfgDbContext db, string catalog, Guid scope, CancellationToken token) =>
        db.CatalogRevisions.AsNoTracking().Where(x => x.Catalog == catalog && (x.ScopeId == Guid.Empty || x.ScopeId == scope))
            .OrderByDescending(x => x.Revision).ToListAsync(token);

    internal static CatalogRevision? Active(IEnumerable<CatalogRevision> history, DateTimeOffset now) =>
        history.FirstOrDefault(x => x.ScopeId == Guid.Empty && x.EffectiveFrom <= now);

    private static IResult View(HttpContext http, string catalog, Guid scope, List<CatalogRevision> history, DateTimeOffset now)
    {
        var active = Active(history, now);
        var own = history.Where(x => x.ScopeId == scope).ToArray();
        var current = scope == Guid.Empty ? active : own.FirstOrDefault();
        var selected = active == null ? [] : current == null ? Codes(active) : Codes(current).Intersect(Codes(active)).ToArray();
        http.Response.Headers.ETag = Tag(own.FirstOrDefault());
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new
        {
            publication = active?.Revision, allowed = scope == Guid.Empty ? Known(catalog) : active == null ? [] : Codes(active),
            selected,
            history = own.Select(x => new { x.Revision, x.Publication, x.EffectiveFrom, x.RecordedAt, codes = Codes(x) }),
        });
    }

    private static string[] Codes(CatalogRevision revision) => revision.Codes.Split(',');
    private static Guid Actor(HttpContext http) => Guid.Parse(http.User.FindFirstValue(SessionClaimTypes.AccountId)!);
    private static string Tag(CatalogRevision? current) => current is null ? "\"0\"" : $"\"{Base64Url.EncodeToString(current.RowVersion)}\"";
    private sealed record Change(string[]? Codes, int? Publication, DateTimeOffset? EffectiveFrom);
}
