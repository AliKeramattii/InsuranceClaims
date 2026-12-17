using System.Security.Claims;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Iam.Api;

internal static class PlatformRoleGrantDirectory
{
    private const int PageSize = 50;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/platform/role-grants")
            .RequireAuthorization(PlatformOrganizationAccess.Policy)
            .WithMetadata(new RequiresSessionMetadata());
        group.MapGet("", ListAsync).WithName("ListPlatformRoleGrants");
        group.MapGet("{grantId}", GetAsync).WithName("GetPlatformRoleGrant");
    }

    private static async Task<IResult> ListAsync(int? page, HttpContext http, IamDbContext database,
        IDisclosureAudit audit, CancellationToken token)
    {
        if (page is < 1 or > int.MaxValue / PageSize)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["page"] = ["Invalid page number."] });
        }

        int pageNumber = page ?? 1;
        List<PlatformRoleGrantView> items = await Page(database, pageNumber).ToListAsync(token);
        bool more = items.Count > PageSize;
        if (more)
        {
            items.RemoveAt(PageSize);
        }

        await RecordReadAsync(http, audit, "PlatformRoleGrant.List", "PlatformRoleGrantDirectory", Guid.Empty, token);
        return Results.Ok(new { items, nextPage = more ? pageNumber + 1 : (int?)null });
    }

    private static async Task<IResult> GetAsync(string grantId, HttpContext http, IamDbContext database,
        IDisclosureAudit audit, CancellationToken token)
    {
        if (!Guid.TryParse(grantId, out Guid id) || id == Guid.Empty)
        {
            return new ApiProblem(StatusCodes.Status404NotFound);
        }

        PlatformRoleGrantView? grant = await Project(database.PlatformRoleGrants.AsNoTracking()
            .Where(x => x.PlatformGrantId == id)).SingleOrDefaultAsync(token);
        if (grant is null)
        {
            return new ApiProblem(StatusCodes.Status404NotFound);
        }

        await RecordReadAsync(http, audit, "PlatformRoleGrant.Read", "PlatformRoleGrant", id, token);
        return Results.Ok(grant);
    }

    internal static IQueryable<PlatformRoleGrantView> Page(IamDbContext database, int page) =>
        Project(database.PlatformRoleGrants.AsNoTracking()
            .OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.PlatformGrantId)
            .Skip((page - 1) * PageSize).Take(PageSize + 1));

    private static IQueryable<PlatformRoleGrantView> Project(IQueryable<PlatformRoleGrant> grants) =>
        grants.Select(x => new PlatformRoleGrantView(x.PlatformGrantId, x.AccountId, x.RoleCode, x.GrantState,
            x.EffectiveFrom, x.EffectiveUntil));

    private static async Task RecordReadAsync(HttpContext http, IDisclosureAudit audit, string action, string resourceKind,
        Guid resourceId, CancellationToken token)
    {
        Guid actor = Guid.Parse(http.User.FindFirstValue(SessionClaimTypes.AccountId)!);
        await audit.RecordDisclosureAsync(new AuditEffect(action, actor, null, null, resourceKind, resourceId)
            { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
    }
}

internal sealed record PlatformRoleGrantView(Guid GrantId, Guid AccountId, string RoleCode, string GrantState,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveUntil)
{
    // IAM stores evidence references and effective dates. There is no persisted lifecycle event
    // with an authoritative actor or decision time for this grant.
    public Guid? GrantedByAccountId => null;
    public DateTimeOffset? GrantedAt => null;
    public Guid? RevokedByAccountId => null;
    public DateTimeOffset? RevokedAt => null;
}
