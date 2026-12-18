using System.Buffers.Text;
using System.Data;
using System.Security.Claims;
using System.Text.Json.Serialization;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Org.Api;

internal static class DelegationEndpoints
{
    private const string ResourceKind = "AuthorityDelegation";
    private const int PageSize = 50;
    private const string EmptyVersion = "\"0\"";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        MapGroup(endpoints, "/api/organization/delegations", DelegationAuthorization.BrokeragePolicy, "Brokerage");
        MapGroup(endpoints, "/api/insurer/organization-delegations", DelegationAuthorization.InsurerPolicy, "Insurer");
        MapGroup(endpoints, PlatformOrganizationAccess.Route + "/{organizationId:guid}/delegations",
            PlatformOrganizationAccess.Policy, "Platform");
    }

    private static void MapGroup(IEndpointRouteBuilder endpoints, string route, string policy, string prefix)
    {
        var group = endpoints.MapGroup(route).RequireAuthorization(policy).WithMetadata(new RequiresSessionMetadata());
        group.MapGet("", ListAsync).WithName($"List{prefix}Delegations");
        group.MapGet("{delegationId:guid}", GetAsync).WithName($"Get{prefix}Delegation");
        group.MapPost("{delegationId:guid}", GrantAsync).WithName($"Grant{prefix}Delegation");
        group.MapPost("{delegationId:guid}/revoke", RevokeAsync).WithName($"Revoke{prefix}Delegation");
    }

    private static async Task<IResult> ListAsync(int? page, HttpContext http, OrgDbContext database,
        IDisclosureAudit audit, TimeProvider clock, CancellationToken token)
    {
        if (page is < 1 or > int.MaxValue / PageSize)
        {
            return Invalid();
        }
        if (await ActorAsync(http, database, token) is not { } actor)
        {
            return Unavailable();
        }

        List<DelegationView> rows = await Visible(database, actor, clock.GetUtcNow())
            .OrderByDescending(x => x.Detail.EffectiveFrom).ThenBy(x => x.Detail.DelegationId)
            .Skip(((page ?? 1) - 1) * PageSize).Take(PageSize + 1).ToListAsync(token);
        await audit.RecordDisclosureAsync(new AuditEffect("OrganizationDelegation.List", actor.AccountId, actor.TenantId,
            ActingOrganization(actor), "Organization", actor.OrganizationId), token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new
        {
            items = rows.Take(PageSize).Select(x => x.Detail),
            nextPage = rows.Count > PageSize ? (page ?? 1) + 1 : (int?)null,
            grantableOperations = actor.PlatformGrantId.HasValue ? DelegationPermissions.Codes(actor.Insurer) : [],
        });
    }

    private static async Task<IResult> GetAsync(Guid delegationId, HttpContext http, OrgDbContext database,
        IDisclosureAudit audit, TimeProvider clock, CancellationToken token)
    {
        if (await ActorAsync(http, database, token) is not { } actor
            || await Visible(database, actor, clock.GetUtcNow()).SingleOrDefaultAsync(x => x.Detail.DelegationId == delegationId, token)
                is not { } view)
        {
            return Unavailable();
        }

        await audit.RecordDisclosureAsync(Effect("OrganizationDelegation.Read", actor, delegationId, view.RowVersion), token);
        bool platform = actor.PlatformGrantId.HasValue;
        var detail = view.Detail with
        {
            CanSubdelegate = !platform && await SourceAsync(database, actor, delegationId, clock.GetUtcNow(), token) is not null,
            CanRevoke = !view.Detail.RevokedAt.HasValue && (platform || (view.Detail.SourceDelegationId is Guid source
                && await SourceAsync(database, actor, source, clock.GetUtcNow(), token) is not null)),
        };
        return Respond(http, new DelegationView(detail, view.RowVersion));
    }

    private static async Task<IResult> GrantAsync(Guid delegationId, GrantDelegation request, HttpContext http,
        OrgDbContext database, IStaffAccountDirectory accounts, IAuditTrail audit, IFreshMfaEvidence fresh,
        TimeProvider clock, CancellationToken token)
    {
        if (delegationId == Guid.Empty || request.MembershipId == Guid.Empty || request.ExpiresAt is not { } expires)
        {
            return Invalid();
        }
        if (RequireVersion(http, EmptyVersion) is { } precondition)
        {
            return precondition;
        }
        if (await ActorAsync(http, database, token) is not { } actor)
        {
            return Unavailable();
        }

        bool platform = actor.PlatformGrantId.HasValue;
        if (platform ? request.SourceDelegationId.HasValue : request.MayDelegate || request.SourceDelegationId is null)
        {
            return Denied();
        }
        if (DelegationPermissions.Find(request.Operation, actor.Insurer) is not { } operation)
        {
            return Denied();
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        await MembershipWriteLock.AcquireAsync(database, actor.OrganizationId, token);
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset until = expires.ToUniversalTime();
        if (until <= now)
        {
            return Invalid();
        }

        ActiveDelegation? source = null;
        if (!platform)
        {
            source = await SourceAsync(database, actor, request.SourceDelegationId.GetValueOrDefault(), now, token);
            if (source is null || source.Operation != operation.Code || source.ResourceKind != operation.ResourceKind
                || until > source.Until || until > source.MemberUntil || until > source.RoleUntil)
            {
                return Denied();
            }
        }

        string roleType = request.MayDelegate ? DelegationPermissions.AdministratorRole(actor.Insurer)
            : operation.RoleTypes.Single();
        var candidates = await DelegationAuthority.ActiveRoles(database, now).Where(x =>
            x.OrganizationId == actor.OrganizationId && x.MembershipId == request.MembershipId && x.RoleType == roleType)
            .Take(2).ToListAsync(token);
        if (candidates.Count != 1)
        {
            return Unavailable();
        }

        DelegationRole target = candidates[0];
        if (target.AccountId == actor.AccountId || until > target.MemberUntil || until > target.RoleUntil)
        {
            return Denied();
        }
        if (!await accounts.HasAnyActiveStaffAsync([target.AccountId], transaction.GetDbTransaction(), token))
        {
            return Unavailable();
        }

        var permission = await database.Permissions.SingleOrDefaultAsync(x =>
            x.OrganizationId == actor.OrganizationId && x.OperationCode == operation.Code
            && x.PermittedResourceKind == operation.ResourceKind && x.PermissionPolicyVersion == 1, token);
        if (await database.AuthorityDelegations.AnyAsync(x => x.OrganizationId == actor.OrganizationId && x.DelegationId == delegationId, token)
            || (permission is not null && await DelegationAuthority.EffectiveBindings(database, now).AnyAsync(x =>
                x.MembershipId == target.MembershipId && x.PermissionId == permission.PermissionId
                && x.MayDelegate == request.MayDelegate, token)))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "delegation_exists");
        }
        if (source is not null && (permission is null || source.PermissionId != permission.PermissionId))
        {
            return Denied();
        }
        string action = platform ? DelegationActions.PlatformGrant : DelegationActions.Grant;
        if (!await fresh.IsValidAsync(http, action, token))
        {
            return FreshRequired();
        }

        if (permission is null)
        {
            permission = new Permission
            {
                PermissionId = Guid.NewGuid(), OrganizationId = actor.OrganizationId, OperationCode = operation.Code,
                PermittedResourceKind = operation.ResourceKind, PermissionPolicyVersion = 1,
            };
            database.Permissions.Add(permission);
        }
        // A platform decision enables eligibility for this approved operation. The ceiling is a separate record.
        if (platform)
        {
            permission.DelegationEligible = true;
        }

        AuthorityDelegation delegation = new()
        {
            DelegationId = delegationId, OrganizationId = actor.OrganizationId, GranteeRoleGrantId = target.RoleGrantId,
            GranteeRoleVersion = target.RoleVersion, PermissionId = permission.PermissionId, SourceDelegationId = source?.Id,
            IssuingPlatformGrantId = actor.PlatformGrantId, MayDelegate = request.MayDelegate,
            EffectiveFrom = now, EffectiveUntil = until,
        };
        database.AuthorityDelegations.Add(delegation);
        await database.SaveChangesAsync(token);
        await audit.AppendAsync(transaction.GetDbTransaction(), Effect(action, actor, delegationId, delegation.RowVersion), token);
        await transaction.CommitAsync(token);
        DelegationDetail detail = new()
        {
            DelegationId = delegationId, MembershipId = target.MembershipId, RoleType = roleType, Operation = operation.Code,
            MayDelegate = request.MayDelegate, SourceDelegationId = source?.Id, EffectiveFrom = now,
            EffectiveUntil = until, IsEffective = true,
        };
        return Respond(http, new DelegationView(detail, delegation.RowVersion), created: true);
    }

    private static async Task<IResult> RevokeAsync(Guid delegationId, HttpContext http, OrgDbContext database,
        IAuditTrail audit, IFreshMfaEvidence fresh, TimeProvider clock, CancellationToken token)
    {
        if (await ActorAsync(http, database, token) is not { } actor)
        {
            return Unavailable();
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        await MembershipWriteLock.AcquireAsync(database, actor.OrganizationId, token);
        DateTimeOffset now = clock.GetUtcNow();
        DelegationView? view = await Visible(database, actor, now).SingleOrDefaultAsync(x => x.Detail.DelegationId == delegationId, token);
        if (view is null)
        {
            return Unavailable();
        }
        if (RequireVersion(http, Tag(view.RowVersion)) is { } precondition)
        {
            return precondition;
        }

        bool platform = actor.PlatformGrantId.HasValue;
        if (!platform && (view.Detail.SourceDelegationId is not Guid sourceId
            || await SourceAsync(database, actor, sourceId, now, token) is null))
        {
            return Denied();
        }
        if (view.Detail.RevokedAt.HasValue)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "delegation_revoked");
        }

        string action = platform ? DelegationActions.PlatformRevoke : DelegationActions.Revoke;
        if (!await fresh.IsValidAsync(http, action, token))
        {
            return FreshRequired();
        }

        var delegation = await database.AuthorityDelegations.SingleAsync(x =>
            x.OrganizationId == actor.OrganizationId && x.DelegationId == delegationId, token);
        delegation.RevokedAt = now;
        await database.SaveChangesAsync(token);
        await audit.AppendAsync(transaction.GetDbTransaction(), Effect(action, actor, delegationId, delegation.RowVersion), token);
        await transaction.CommitAsync(token);
        return Respond(http, new DelegationView(view.Detail with { RevokedAt = now, IsEffective = false }, delegation.RowVersion));
    }

    private static async Task<DelegationActor?> ActorAsync(HttpContext http, OrgDbContext database, CancellationToken token)
    {
        if (http.Features.Get<DelegationActor>() is { } member)
        {
            return member;
        }
        if (!PlatformOrganizationAccess.IsAllowed(http.User, http)
            || !Guid.TryParse(http.Request.RouteValues["organizationId"]?.ToString(), out Guid organizationId))
        {
            return null;
        }

        var target = await (from organization in database.Organizations
                            join tenancy in database.BrokerageTenants
                                on organization.OrganizationId equals tenancy.OrganizationId into tenancies
                            from tenant in tenancies.DefaultIfEmpty()
                            where organization.OrganizationId == organizationId
                            select new { organization.OrganizationType, TenantId = (Guid?)tenant.TenantId }).SingleOrDefaultAsync(token);
        return target is null ? null : new(Guid.Parse(http.User.FindFirstValue(SessionClaimTypes.AccountId)!),
            organizationId, null, target.TenantId, Guid.Parse(http.User.FindFirstValue(SessionClaimTypes.PlatformGrantId)!),
            target.OrganizationType == "InsuranceCompany");
    }

    private static Task<ActiveDelegation?> SourceAsync(OrgDbContext database, DelegationActor actor, Guid sourceId,
        DateTimeOffset now, CancellationToken token)
    {
        string admin = DelegationPermissions.AdministratorRole(actor.Insurer);
        return DelegationAuthority.ActiveBindings(database, now).SingleOrDefaultAsync(source =>
            source.Id == sourceId && source.OrganizationId == actor.OrganizationId && source.MayDelegate && source.SourceId == null
            && source.MembershipId == actor.MembershipId && source.AccountId == actor.AccountId && source.RoleType == admin, token);
    }

    internal static IQueryable<DelegationView> Visible(OrgDbContext database, DelegationActor actor, DateTimeOffset now)
    {
        bool all = actor.PlatformGrantId.HasValue;
        var effective = DelegationAuthority.EffectiveBindings(database, now);
        return from delegation in database.AuthorityDelegations.AsNoTracking()
               join grant in database.MembershipRoleGrants on delegation.GranteeRoleGrantId equals grant.RoleGrantId
               join role in database.OrganizationRoles on grant.RoleId equals role.RoleId
               join permission in database.Permissions on delegation.PermissionId equals permission.PermissionId
               where delegation.OrganizationId == actor.OrganizationId && (all || grant.MembershipId == actor.MembershipId
                   || (from source in database.AuthorityDelegations
                       join sourceGrant in database.MembershipRoleGrants on source.GranteeRoleGrantId equals sourceGrant.RoleGrantId
                       where source.OrganizationId == delegation.OrganizationId && source.DelegationId == delegation.SourceDelegationId
                           && sourceGrant.MembershipId == actor.MembershipId
                       select source.DelegationId).Any())
               select new DelegationView
               {
                   Detail = new DelegationDetail
                   {
                       DelegationId = delegation.DelegationId, MembershipId = grant.MembershipId, RoleType = role.RoleTypeCode,
                       Operation = permission.OperationCode, MayDelegate = delegation.MayDelegate, SourceDelegationId = delegation.SourceDelegationId,
                       EffectiveFrom = delegation.EffectiveFrom, EffectiveUntil = delegation.EffectiveUntil, RevokedAt = delegation.RevokedAt,
                       IsEffective = effective.Any(x => x.OrganizationId == delegation.OrganizationId && x.Id == delegation.DelegationId),
                   },
                   RowVersion = delegation.RowVersion,
               };
    }

    private static AuditEffect Effect(string action, DelegationActor actor, Guid id, byte[] version) =>
        new(action, actor.AccountId, actor.TenantId, ActingOrganization(actor), ResourceKind, id)
        { ResourceVersion = Base64Url.EncodeToString(version) };

    private static Guid? ActingOrganization(DelegationActor actor) => actor.PlatformGrantId.HasValue ? null : actor.OrganizationId;

    private static IResult Respond(HttpContext http, DelegationView view, bool created = false)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.ETag = Tag(view.RowVersion);
        return created ? Results.Created($"{http.Request.PathBase}{http.Request.Path}", view.Detail) : Results.Ok(view.Detail);
    }

    private static ApiProblem? RequireVersion(HttpContext http, string expected) => http.Request.Headers.IfMatch switch
    {
        { Count: 0 } => new(StatusCodes.Status428PreconditionRequired),
        [{ } version] when version == expected => null,
        _ => new(StatusCodes.Status412PreconditionFailed, "stale_version"),
    };

    private static string Tag(byte[] version) => $"\"{Base64Url.EncodeToString(version)}\"";
    private static ApiProblem Invalid() => new(StatusCodes.Status400BadRequest, "invalid_request");
    private static ApiProblem Unavailable() => new(StatusCodes.Status404NotFound, "resource_unavailable");
    private static ApiProblem Denied() => new(StatusCodes.Status403Forbidden, "delegation_scope_denied");
    private static ApiProblem FreshRequired() => new(StatusCodes.Status403Forbidden, "fresh_mfa_required");
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record GrantDelegation(Guid MembershipId, string? Operation, DateTimeOffset? ExpiresAt,
    Guid? SourceDelegationId, bool MayDelegate = false);

internal sealed record DelegationDetail
{
    public Guid DelegationId { get; init; }
    public Guid MembershipId { get; init; }
    public required string RoleType { get; init; }
    public required string Operation { get; init; }
    public bool MayDelegate { get; init; }
    public Guid? SourceDelegationId { get; init; }
    public DateTimeOffset EffectiveFrom { get; init; }
    public DateTimeOffset EffectiveUntil { get; init; }
    public DateTimeOffset? RevokedAt { get; init; }
    public bool IsEffective { get; init; }
    public bool CanSubdelegate { get; init; }
    public bool CanRevoke { get; init; }
}

internal sealed class DelegationView
{
    internal DelegationView() { }

    internal DelegationView(DelegationDetail detail, byte[] rowVersion)
    {
        Detail = detail;
        RowVersion = rowVersion;
    }

    public DelegationDetail Detail { get; init; } = null!;
    public byte[] RowVersion { get; init; } = [];
}
