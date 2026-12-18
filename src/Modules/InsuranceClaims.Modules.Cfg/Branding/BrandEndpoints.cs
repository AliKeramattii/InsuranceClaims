using System.Buffers.Text;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Cfg.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Cfg.Branding;

internal static class BrandEndpoints
{
    private const int PageSize = 50;
    private const string ResourceKind = "Brand";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder brand = endpoints.MapGroup("/api/brand").RequireTenantContext();
        brand.MapGet("", GetForTenantAsync).WithName("GetBrandSettings")
            .RequirePermission(TenantOperations.ReadBranding);
        brand.MapGet("history", HistoryAsync).WithName("GetBrandHistory")
            .RequirePermission(TenantOperations.ReadBranding);
        brand.MapPut("draft", SaveDraftAsync).WithName("SaveBrandDraft")
            .RequirePermission(TenantOperations.ManageBranding);
        brand.MapPost("preview", PreviewAsync).WithName("PreviewBrandDraft")
            .RequirePermission(TenantOperations.ManageBranding);
        brand.MapPost("publish", PublishAsync).WithName("PublishBrandDraft")
            .RequirePermission(TenantOperations.PublishBranding);
        brand.MapPost("rollback/{version:int}", RollbackAsync).WithName("RollbackBrand")
            .RequirePermission(TenantOperations.PublishBranding);
        brand.MapPost("reset", ResetAsync).WithName("ResetBrand")
            .RequirePermission(TenantOperations.PublishBranding);
    }

    private static async Task<IResult> GetForTenantAsync(HttpContext http, CfgDbContext database,
        IAuthorizationService authorization, CancellationToken token)
    {
        // Presentation hints use the same live authorization as the commands.
        bool canManage = (await authorization.AuthorizeAsync(http.User, http,
            [new TenantPermissionRequirement(TenantOperations.ManageBranding)])).Succeeded;
        bool canPublish = (await authorization.AuthorizeAsync(http.User, http,
            [new TenantPermissionRequirement(TenantOperations.PublishBranding)])).Succeeded;
        return await GetAsync(http, database, token, new(canManage, canPublish));
    }

    internal static async Task<IResult> GetAsync(HttpContext http, CfgDbContext database, CancellationToken cancellationToken,
        BrandActions? actions = null)
    {
        var current = await (
            from profile in database.Profiles.AsNoTracking()
            join publication in database.Publications.AsNoTracking()
                on new { profile.OwnerTenantId, Version = profile.PublishedVersion }
                equals new { publication.OwnerTenantId, publication.Version } into publications
            from publication in publications.DefaultIfEmpty()
            select new { Profile = profile, Publication = publication })
            .SingleOrDefaultAsync(cancellationToken);

        return Response(http, current?.Profile, current?.Publication, actions);
    }

    internal static async Task<IResult> HistoryAsync(
        int? beforeVersion, HttpContext http, CfgDbContext database, CancellationToken cancellationToken)
    {
        if (beforeVersion is <= 0)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["beforeVersion"] = ["Must be greater than zero."],
            });
        }

        List<BrandPublicationSummary> items = await database.Publications.AsNoTracking()
            .Where(x => beforeVersion == null || x.Version < beforeVersion)
            .OrderByDescending(x => x.Version).Take(PageSize + 1)
            .Select(x => new BrandPublicationSummary(x.Version, new BrandColors(x.PrimaryColor, x.AccentColor),
                x.Action, x.RestoredVersion, x.ActorAccountId, x.PublishedAt))
            .ToListAsync(cancellationToken);
        int? cursor = null;
        if (items.Count > PageSize)
        {
            items.RemoveAt(PageSize);
            cursor = items[^1].Version;
        }

        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new BrandHistory(items, cursor));
    }

    private static Task<IResult> SaveDraftAsync(BrandColors colors, HttpContext http, CfgDbContext database,
        ICurrentTenant tenant, IAuditTrail audit, TimeProvider clock, CancellationToken cancellationToken)
        => ValidateColors(colors) is { } invalid ? Task.FromResult<IResult>(invalid)
            : ChangeForTenantAsync(BrandAction.SaveDraft, colors, null, http, database, tenant, audit, clock, cancellationToken);

    internal static ApiProblem? ValidateColors(BrandColors colors)
    {
        Dictionary<string, string[]> errors = [];
        if (!BrandColorRules.IsHexColor(colors.PrimaryColor))
        {
            errors["primaryColor"] = ["Must be a six-digit hexadecimal color beginning with #."];
        }
        if (!BrandColorRules.IsHexColor(colors.AccentColor))
        {
            errors["accentColor"] = ["Must be a six-digit hexadecimal color beginning with #."];
        }

        return errors.Count > 0 ? ApiProblem.InvalidFields(errors) : null;
    }

    private static Task<IResult> PreviewAsync(HttpContext http, CfgDbContext database, ICurrentTenant tenant,
        IAuditTrail audit, TimeProvider clock, CancellationToken cancellationToken) =>
        ChangeForTenantAsync(BrandAction.Preview, null, null, http, database, tenant, audit, clock, cancellationToken);

    private static Task<IResult> PublishAsync(HttpContext http, CfgDbContext database, ICurrentTenant tenant,
        IAuditTrail audit, TimeProvider clock, CancellationToken cancellationToken) =>
        ChangeForTenantAsync(BrandAction.Publish, null, null, http, database, tenant, audit, clock, cancellationToken);

    private static Task<IResult> RollbackAsync(int version, HttpContext http, CfgDbContext database, ICurrentTenant tenant,
        IAuditTrail audit, TimeProvider clock, CancellationToken cancellationToken) =>
        ChangeForTenantAsync(BrandAction.Rollback, null, version, http, database, tenant, audit, clock, cancellationToken);

    private static Task<IResult> ResetAsync(HttpContext http, CfgDbContext database, ICurrentTenant tenant,
        IAuditTrail audit, TimeProvider clock, CancellationToken cancellationToken) =>
        ChangeForTenantAsync(BrandAction.Reset, null, null, http, database, tenant, audit, clock, cancellationToken);

    private static Task<IResult> ChangeForTenantAsync(BrandAction action, BrandColors? colors, int? restoredVersion,
        HttpContext http, CfgDbContext database, ICurrentTenant tenant, IAuditTrail audit,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        TenantContext actor = tenant.Context!;
        return ChangeAsync(action, colors, restoredVersion, http, database,
            new BrandActor(actor.AccountId, actor.TenantId, actor.OrganizationId), audit, clock, cancellationToken);
    }

    internal static async Task<IResult> ChangeAsync(BrandAction action, BrandColors? colors, int? restoredVersion,
        HttpContext http, CfgDbContext database, BrandActor actor, IAuditTrail audit,
        TimeProvider clock, CancellationToken cancellationToken, IFreshMfaEvidence? platformMfa = null)
    {
        var condition = http.Request.Headers.IfMatch;
        if (condition.Count == 0)
        {
            return new ApiProblem(StatusCodes.Status428PreconditionRequired);
        }

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        // The range lock also serializes the first write, when this tenant has no profile row yet.
        BrandProfile? current = await database.Profiles
            .FromSql($"SELECT * FROM dbo.Cfg_BrandProfile WITH (UPDLOCK, HOLDLOCK) WHERE OwnerTenantId = {actor.TenantId}")
            .SingleOrDefaultAsync(cancellationToken);
        if (condition.Count != 1 || !string.Equals(condition[0], Tag(current), StringComparison.Ordinal))
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed);
        }

        string auditAction = platformMfa is null ? $"Brand.{action}" : PlatformOrganizationAccess.BrandPrefix + action;
        if (platformMfa is not null && !await platformMfa.IsValidAsync(http, auditAction, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }

        BrandProfile profile = current ?? new BrandProfile
        {
            OwnerTenantId = actor.TenantId,
            OrganizationId = actor.OrganizationId,
        };
        BrandColors? draft = Draft(profile);
        BrandColors? next = null;
        switch (action)
        {
            case BrandAction.SaveDraft:
                profile.DraftPrimaryColor = colors!.PrimaryColor.ToUpperInvariant();
                profile.DraftAccentColor = colors.AccentColor.ToUpperInvariant();
                profile.Previewed = false;
                break;
            case BrandAction.Preview when draft is not null:
                profile.Previewed = true;
                break;
            case BrandAction.Publish when draft is not null:
                if (!profile.Previewed)
                {
                    return Conflict("brand_preview_required");
                }
                next = draft;
                profile.DraftPrimaryColor = null;
                profile.DraftAccentColor = null;
                profile.Previewed = false;
                break;
            case BrandAction.Rollback:
                if (restoredVersion is not > 0 || restoredVersion >= profile.PublishedVersion)
                {
                    return Conflict("brand_version_not_previous");
                }
                next = await database.Publications.AsNoTracking().Where(x => x.Version == restoredVersion)
                    .Select(x => new BrandColors(x.PrimaryColor, x.AccentColor)).SingleOrDefaultAsync(cancellationToken);
                if (next is null)
                {
                    return new ApiProblem(StatusCodes.Status404NotFound);
                }
                break;
            case BrandAction.Reset:
                next = BrandColorRules.Defaults;
                break;
            default:
                return Conflict("brand_draft_required");
        }

        BrandPublication? publication;
        if (next is not null)
        {
            if (!BrandColorRules.IsReadable(next))
            {
                return Conflict("brand_contrast_insufficient");
            }
            publication = new BrandPublication
            {
                OwnerTenantId = actor.TenantId,
                Version = checked(++profile.PublishedVersion),
                PrimaryColor = next.PrimaryColor,
                AccentColor = next.AccentColor,
                Action = action.ToString(),
                RestoredVersion = restoredVersion,
                ActorAccountId = actor.AccountId,
                PublishedAt = clock.GetUtcNow(),
            };
            database.Publications.Add(publication);
        }
        else
        {
            publication = await database.Publications.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Version == profile.PublishedVersion, cancellationToken);
        }

        if (current is null)
        {
            database.Profiles.Add(profile);
        }
        else
        {
            // Advance the ETag even for a repeated value entered with a fresh precondition.
            database.Entry(profile).Property(x => x.Previewed).IsModified = true;
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed);
        }

        await audit.AppendAsync(transaction.GetDbTransaction(),
            new AuditEffect(auditAction, actor.AccountId, actor.TenantId,
                platformMfa is null ? actor.OrganizationId : null, ResourceKind, actor.TenantId)
            {
                ResourceVersion = VersionOf(profile),
            }, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Response(http, profile, publication);
    }

    private static IResult Response(HttpContext http, BrandProfile? profile, BrandPublication? publication, BrandActions? actions = null)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.ETag = Tag(profile);
        BrandColors? draft = Draft(profile);
        return Results.Ok(new BrandSettingsDetail(draft, profile?.Previewed ?? false,
            draft is not null && BrandColorRules.IsReadable(draft),
            publication is null ? null : new BrandPublicationSummary(publication.Version,
                new BrandColors(publication.PrimaryColor, publication.AccentColor), publication.Action,
                publication.RestoredVersion, publication.ActorAccountId, publication.PublishedAt), actions));
    }

    private static BrandColors? Draft(BrandProfile? profile) =>
        profile?.DraftPrimaryColor is { } primary && profile.DraftAccentColor is { } accent
            ? new BrandColors(primary, accent) : null;

    private static string Tag(BrandProfile? profile) => $"\"{VersionOf(profile)}\"";

    private static string VersionOf(BrandProfile? profile) =>
        profile is null ? "0" : Base64Url.EncodeToString(profile.RowVersion);

    private static ApiProblem Conflict(string code) => new(StatusCodes.Status409Conflict, code);

    internal sealed record BrandActor(Guid AccountId, Guid TenantId, Guid OrganizationId);

    internal enum BrandAction { SaveDraft, Preview, Publish, Rollback, Reset }
}

internal sealed record BrandActions(bool CanManage, bool CanPublish);

internal sealed record BrandSettingsDetail(BrandColors? Draft, bool Previewed, bool DraftReadable,
    BrandPublicationSummary? Published, BrandActions? Actions = null);

internal sealed record BrandPublicationSummary(int Version, BrandColors Colors, string Action, int? RestoredVersion,
    Guid ActorAccountId, DateTimeOffset PublishedAt);

internal sealed record BrandHistory(IReadOnlyList<BrandPublicationSummary> Items, int? NextBeforeVersion);
