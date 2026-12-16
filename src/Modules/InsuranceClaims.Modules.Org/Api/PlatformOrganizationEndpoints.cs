using System.Buffers.Text;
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
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org.Api;

internal static partial class PlatformOrganizationEndpoints
{
    private const string Brokerage = "Brokerage";
    private const string Insurer = "InsuranceCompany";
    private const string Active = "Active";
    private const string Suspended = "Suspended";
    private const string ResourceKind = "Organization";
    private const int PageSize = 50;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var accounts = endpoints.MapGroup("/api/platform/accounts")
            .RequireAuthorization(PlatformOrganizationAccess.Policy)
            .WithMetadata(new RequiresSessionMetadata());
        accounts.MapGet("", ListStaffAccountsAsync).WithName("ListPlatformStaffAccounts");
        accounts.MapGet("{accountId}/memberships", ListAccountMembershipsAsync).WithName("ListPlatformStaffAccountMemberships");

        var relationships = endpoints.MapGroup("/api/platform/organization-relationships")
            .RequireAuthorization(PlatformOrganizationAccess.Policy)
            .WithMetadata(new RequiresSessionMetadata());
        relationships.MapGet("", ListRelationshipsAsync).WithName("ListPlatformRelationships");
        relationships.MapGet("{relationshipId}/history", ListRelationshipHistoryAsync).WithName("ListPlatformRelationshipHistory");

        var group = endpoints.MapGroup(PlatformOrganizationAccess.Route)
            .RequireAuthorization(PlatformOrganizationAccess.Policy)
            .WithMetadata(new RequiresSessionMetadata());
        group.MapGet("", ListAsync).WithName("ListPlatformOrganizations");
        group.MapGet("{organizationId:guid}", GetAsync).WithName("GetPlatformOrganization");
        group.MapPost("{organizationId:guid}", CreateAsync).WithName("CreatePlatformOrganization");
        group.MapPut("{organizationId:guid}", UpdateAsync).WithName("UpdatePlatformOrganization");
        group.MapPost("{organizationId:guid}/initial-admin", AssignInitialAdminAsync).WithName("AssignInitialOrganizationAdmin");
        group.MapGet("{organizationId}/memberships", ListMembershipsAsync).WithName("ListPlatformOrganizationMemberships");
        group.MapGet("{organizationId}/memberships/{membershipId}/role-grants", ListMembershipRoleGrantsAsync)
            .WithName("ListPlatformMembershipRoleGrants");
        group.MapGet("{organizationId}/roles/{roleId}/permissions", ListRolePermissionsAsync)
            .WithName("ListPlatformOrganizationRolePermissions");
        group.MapPost("{organizationId:guid}/suspend", SuspendAsync).WithName("SuspendPlatformOrganization");
        group.MapPost("{organizationId:guid}/reactivate", ReactivateAsync).WithName("ReactivatePlatformOrganization");
        group.MapGet("{organizationId}/access-history", ListAccessHistoryAsync).WithName("ListPlatformOrganizationAccessHistory");
        group.MapGet("{organizationId:guid}/subscription", ListSubscriptionsAsync).WithName("ListBrokerageSubscriptionRecords");
        group.MapPost("{organizationId:guid}/subscription", RecordSubscriptionAsync).WithName("RecordBrokerageSubscription");
    }

    private static async Task<IResult> ListAsync(int? page, HttpContext http, OrgDbContext database,
        IDisclosureAudit audit, CancellationToken token)
    {
        if (page is < 1 or > int.MaxValue / PageSize)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["page"] = ["Invalid page number."] });
        }

        int offset = ((page ?? 1) - 1) * PageSize;
        List<PlatformOrganizationDetail> items = await Details(database)
            .OrderBy(x => x.DisplayName).ThenBy(x => x.OrganizationId)
            .Skip(offset).Take(PageSize + 1).ToListAsync(token);
        bool more = items.Count > PageSize;
        if (more)
        {
            items.RemoveAt(PageSize);
        }

        await audit.RecordDisclosureAsync(new AuditEffect("PlatformOrganization.List", Actor(http), null, null,
            "OrganizationDirectory", Guid.Empty), token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items, nextPage = more ? (page ?? 1) + 1 : (int?)null });
    }

    private static async Task<IResult> GetAsync(Guid organizationId, HttpContext http, OrgDbContext database,
        IDisclosureAudit audit, CancellationToken token)
    {
        PlatformOrganizationDetail? detail = await Details(database).SingleOrDefaultAsync(x => x.OrganizationId == organizationId, token);
        if (detail is null)
        {
            return Unavailable();
        }

        await audit.RecordDisclosureAsync(new AuditEffect("PlatformOrganization.Read", Actor(http), detail.TenantId,
            null, ResourceKind, organizationId) { ResourceVersion = VersionOf(detail.RowVersion) }, token);
        return Respond(http, detail);
    }

    private static async Task<IResult> CreateAsync(Guid organizationId, CreatePlatformOrganization request,
        HttpContext http, OrgDbContext database, IAuditTrail audit, IFreshMfaEvidence mfa,
        TimeProvider clock, CancellationToken token)
    {
        if (organizationId == Guid.Empty || request.OrganizationType is not (Brokerage or Insurer)
            || NameOf(request.DisplayName) is not { } name)
        {
            return InvalidRequest();
        }
        if (RequireVersion(http, "\"0\"") is { } precondition)
        {
            return precondition;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(token);
        await LockNamesAsync(database, token);
        if (await LockOrganization(database, organizationId).AnyAsync(token)
            || await NameExistsAsync(database, request.OrganizationType, name, organizationId, token))
        {
            return Conflict("organization_exists");
        }
        if (!await mfa.IsValidAsync(http, PlatformOrganizationAccess.Create, token))
        {
            return FreshMfaRequired();
        }

        DateTimeOffset now = clock.GetUtcNow();
        Organization organization = new()
        {
            OrganizationId = organizationId, OrganizationType = request.OrganizationType, DisplayName = name,
            AccessState = Active, StateEffectiveAt = now,
        };
        database.Organizations.Add(organization);
        Guid? tenantId = null;
        if (organization.OrganizationType == Brokerage)
        {
            tenantId = Guid.NewGuid();
            database.BrokerageTenants.Add(new BrokerageTenant
            {
                TenantId = tenantId.Value, OrganizationId = organizationId, EstablishedAt = now,
            });
        }

        await database.SaveChangesAsync(token);
        PlatformOrganizationDetail detail = Detail(organization, tenantId);
        await WriteAuditAsync(audit, transaction, PlatformOrganizationAccess.Create, http, detail, token);
        await transaction.CommitAsync(token);
        return Respond(http, detail, created: true);
    }

    private static async Task<IResult> UpdateAsync(Guid organizationId, UpdatePlatformOrganization request,
        HttpContext http, OrgDbContext database, IAuditTrail audit, IFreshMfaEvidence mfa, CancellationToken token)
    {
        if (NameOf(request.DisplayName) is not { } name)
        {
            return InvalidRequest();
        }

        await using var transaction = await database.Database.BeginTransactionAsync(token);
        await LockNamesAsync(database, token);
        Organization? organization = await LockOrganization(database, organizationId).SingleOrDefaultAsync(token);
        if (organization is null)
        {
            return Unavailable();
        }
        if (RequireVersion(http, TagOf(organization.RowVersion)) is { } precondition)
        {
            return precondition;
        }
        if (await NameExistsAsync(database, organization.OrganizationType, name, organizationId, token))
        {
            return Conflict("organization_exists");
        }
        if (!await mfa.IsValidAsync(http, PlatformOrganizationAccess.Update, token))
        {
            return FreshMfaRequired();
        }

        organization.DisplayName = name;
        database.Entry(organization).Property(x => x.DisplayName).IsModified = true;
        await database.SaveChangesAsync(token);
        PlatformOrganizationDetail detail = Detail(organization, await FindTenantAsync(database, organizationId, token));
        await WriteAuditAsync(audit, transaction, PlatformOrganizationAccess.Update, http, detail, token);
        await transaction.CommitAsync(token);
        return Respond(http, detail);
    }

    private static async Task<IResult> AssignInitialAdminAsync(Guid organizationId, AssignInitialOrganizationAdmin request,
        HttpContext http, OrgDbContext database, IStaffAccountDirectory accounts, IAuditTrail audit, IFreshMfaEvidence mfa,
        TimeProvider clock, CancellationToken token)
    {
        Guid actor = Actor(http);
        if (request.AccountId == Guid.Empty || request.AccountId == actor)
        {
            return InvalidRequest();
        }

        await using var transaction = await database.Database.BeginTransactionAsync(token);
        Organization? organization = await LockOrganization(database, organizationId).SingleOrDefaultAsync(token);
        if (organization is null)
        {
            return Unavailable();
        }
        string version = TagOf(organization.RowVersion);
        if (RequireVersion(http, version) is { } precondition)
        {
            return precondition;
        }
        if (organization.AccessState != Active)
        {
            return Conflict("organization_inactive");
        }

        bool insurer = organization.OrganizationType == Insurer;
        string roleType = insurer ? RoleTypes.InsuranceCompanyAdmin : RoleTypes.BrokerageAdmin;
        if (organization.InitialAdministratorGrantId is not null || await (
            from grant in database.MembershipRoleGrants
            join role in database.OrganizationRoles on grant.RoleId equals role.RoleId
            where grant.OrganizationId == organizationId && role.RoleTypeCode == roleType
            select grant.RoleGrantId).AnyAsync(token))
        {
            return Conflict("initial_admin_already_assigned");
        }

        var shared = transaction.GetDbTransaction();
        if (!await accounts.HasAnyActiveStaffAsync([request.AccountId], shared, token))
        {
            return Conflict("staff_account_unavailable");
        }

        DateTimeOffset now = clock.GetUtcNow();
        var memberships = await database.Memberships
            .Where(x => x.OrganizationId == organizationId && x.AccountId == request.AccountId)
            .Take(2).ToListAsync(token);
        Membership? membership = memberships.Count == 1 ? memberships[0] : null;
        if (memberships.Count > 0 && (membership is null || membership.MembershipState != Active
            || membership.EffectiveFrom is null || membership.EffectiveFrom > now || membership.EffectiveUntil <= now))
        {
            return Conflict("initial_admin_membership_unavailable");
        }
        if (insurer)
        {
            if (request.NominationEvidenceId is not Guid evidenceId || evidenceId == Guid.Empty
                || http.RequestServices.GetService<IInitialInsurerAdministratorEvidence>() is not { } evidence
                || !await evidence.IsVerifiedAsync(evidenceId, organizationId, version, request.AccountId, actor, shared, token))
            {
                return Conflict("insurer_nomination_evidence_unavailable");
            }
        }
        else if (request.NominationEvidenceId.HasValue)
        {
            return InvalidRequest();
        }
        if (!await mfa.IsValidAsync(http, PlatformOrganizationAccess.AssignInitialAdmin, token))
        {
            return FreshMfaRequired();
        }

        bool newMembership = membership is null;
        if (membership is null)
        {
            membership = new Membership
            {
                MembershipId = Guid.NewGuid(), OrganizationId = organizationId, AccountId = request.AccountId,
                MembershipState = Active, EffectiveFrom = now,
            };
            database.Memberships.Add(membership);
        }
        IReadOnlyList<TenantOperation> permissions = insurer
            ? [TenantOperations.ReadRelationships, TenantOperations.ApproveRelationships]
            : [.. RoleDefinitions.MemberAdministration, .. RoleDefinitions.BrokerageSettingsAdministration];
        Guid roleId = await RoleDefinitions.EnsureRoleAsync(database, organizationId, roleType, permissions, token);
        Guid grantId = Guid.NewGuid();
        database.MembershipRoleGrants.Add(new MembershipRoleGrant
        {
            RoleGrantId = grantId, MembershipId = membership.MembershipId, OrganizationId = organizationId,
            RoleId = roleId, GrantState = Active, EffectiveFrom = now,
        });
        organization.InitialAdministratorGrantId = grantId;
        organization.AdminNominationEvidenceId = request.NominationEvidenceId;
        await database.SaveChangesAsync(token);
        PlatformOrganizationDetail detail = Detail(organization, await FindTenantAsync(database, organizationId, token));
        if (newMembership)
        {
            await audit.AppendAsync(shared, new AuditEffect("PlatformOrganization.CreateMembership", actor, detail.TenantId,
                null, "Membership", membership.MembershipId), token);
        }
        await audit.AppendAsync(shared, new AuditEffect("PlatformOrganization.GrantInitialAdminRole", actor, detail.TenantId,
            null, "MembershipRoleGrant", grantId) { OutcomeCode = roleType }, token);
        await WriteAuditAsync(audit, transaction, PlatformOrganizationAccess.AssignInitialAdmin, http, detail, token);
        await transaction.CommitAsync(token);
        return Respond(http, detail);
    }

    private static Task<IResult> SuspendAsync(Guid organizationId, SuspendOrganization request, HttpContext http,
        OrgDbContext database, IOrganizationSessions sessions, IAuditTrail audit, IFreshMfaEvidence mfa,
        TimeProvider clock, CancellationToken token) =>
        request.SuspensionKind is "Commercial" or "Security" && request.DecisionReference != Guid.Empty
            ? ChangeAccessAsync(organizationId, request.DecisionReference, request.SuspensionKind, http, database,
                sessions, audit, mfa, clock, token)
            : Task.FromResult<IResult>(InvalidRequest());

    private static Task<IResult> ReactivateAsync(Guid organizationId, ReactivateOrganization request, HttpContext http,
        OrgDbContext database, IOrganizationSessions sessions, IAuditTrail audit, IFreshMfaEvidence mfa,
        TimeProvider clock, CancellationToken token) =>
        request.DecisionReference != Guid.Empty
            ? ChangeAccessAsync(organizationId, request.DecisionReference, null, http, database, sessions, audit, mfa, clock, token)
            : Task.FromResult<IResult>(InvalidRequest());

    private static async Task<IResult> ChangeAccessAsync(Guid organizationId, Guid decisionReference, string? suspensionKind,
        HttpContext http, OrgDbContext database, IOrganizationSessions sessions, IAuditTrail audit, IFreshMfaEvidence mfa,
        TimeProvider clock, CancellationToken token)
    {
        bool suspending = suspensionKind is not null;
        string operation = suspending ? PlatformOrganizationAccess.Suspend : PlatformOrganizationAccess.Reactivate;
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        Organization? organization = await LockOrganization(database, organizationId).SingleOrDefaultAsync(token);
        if (organization is null)
        {
            return Unavailable();
        }
        string version = TagOf(organization.RowVersion);
        if (RequireVersion(http, version) is { } precondition)
        {
            return precondition;
        }
        if (organization.AccessState != (suspending ? Active : Suspended))
        {
            return Conflict("organization_access_transition_invalid");
        }
        if (!await mfa.IsValidAsync(http, operation, token))
        {
            return FreshMfaRequired();
        }

        var shared = transaction.GetDbTransaction();
        Guid actor = Actor(http);
        string kind = suspensionKind ?? organization.SuspensionKind!;
        if (!suspending && (http.RequestServices.GetService<IOrganizationReactivationEvidence>() is not { } evidence
            || !await evidence.IsVerifiedAsync(decisionReference, organizationId, version, kind, actor, shared, token)))
        {
            return Conflict("organization_reactivation_evidence_unavailable");
        }

        DateTimeOffset now = clock.GetUtcNow();
        organization.AccessState = suspending ? Suspended : Active;
        organization.SuspensionKind = suspensionKind;
        organization.StateEffectiveAt = now;
        await database.SaveChangesAsync(token);

        if (suspending)
        {
            await sessions.RevokeAsync(organizationId, now, shared, token);
        }
        database.OrganizationAccessChanges.Add(new OrganizationAccessChange
        {
            OrganizationId = organizationId, ChangeId = Guid.NewGuid(), DecisionReference = decisionReference,
            ActorAccountId = actor, AccessState = organization.AccessState, SuspensionKind = kind,
            OccurredAt = now, OrganizationVersion = organization.RowVersion,
        });
        await database.SaveChangesAsync(token);

        PlatformOrganizationDetail detail = Detail(organization, await FindTenantAsync(database, organizationId, token));
        await audit.AppendAsync(shared, new AuditEffect(operation, actor, detail.TenantId, null, ResourceKind, organizationId)
        {
            OutcomeCode = kind,
            ResourceVersion = VersionOf(detail.RowVersion),
        }, token);
        await transaction.CommitAsync(token);
        return Respond(http, detail);
    }

    private static Task LockNamesAsync(OrgDbContext database, CancellationToken token) =>
        database.Database.ExecuteSqlRawAsync("""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = N'InsuranceClaims.OrganizationNames',
                @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51000, N'The organization name lock is held by another request.', 1;
            """, token);

    private static IQueryable<Organization> LockOrganization(OrgDbContext database, Guid organizationId) =>
        database.Organizations.FromSql($"""
            SELECT * FROM dbo.Org_Organization WITH (UPDLOCK, HOLDLOCK) WHERE OrganizationId = {organizationId}
            """);

    private static Task<bool> NameExistsAsync(OrgDbContext database, string kind, string name, Guid except, CancellationToken token) =>
        database.Organizations.FromSql($"""
            SELECT * FROM dbo.Org_Organization WITH (UPDLOCK, HOLDLOCK)
            WHERE OrganizationType = {kind} AND LTRIM(RTRIM(DisplayName)) = {name} COLLATE Latin1_General_100_CI_AS
            """).AnyAsync(x => x.OrganizationId != except, token);

    internal static IQueryable<PlatformOrganizationDetail> Details(OrgDbContext database) =>
        from organization in database.Organizations.AsNoTracking()
        join tenant in database.BrokerageTenants on organization.OrganizationId equals tenant.OrganizationId into tenants
        from tenant in tenants.DefaultIfEmpty()
        select new PlatformOrganizationDetail
        {
            OrganizationId = organization.OrganizationId,
            OrganizationType = organization.OrganizationType,
            DisplayName = organization.DisplayName,
            AccessState = organization.AccessState,
            SuspensionKind = organization.SuspensionKind,
            StateEffectiveAt = organization.StateEffectiveAt,
            TenantId = (Guid?)tenant.TenantId,
            InitialAdministratorGrantId = organization.InitialAdministratorGrantId,
            RowVersion = organization.RowVersion,
        };

    private static Task<Guid?> FindTenantAsync(OrgDbContext database, Guid organizationId, CancellationToken token) =>
        database.BrokerageTenants.Where(x => x.OrganizationId == organizationId).Select(x => (Guid?)x.TenantId).SingleOrDefaultAsync(token);

    private static PlatformOrganizationDetail Detail(Organization organization, Guid? tenantId) =>
        new()
        {
            OrganizationId = organization.OrganizationId,
            OrganizationType = organization.OrganizationType,
            DisplayName = organization.DisplayName,
            AccessState = organization.AccessState,
            SuspensionKind = organization.SuspensionKind,
            StateEffectiveAt = organization.StateEffectiveAt,
            TenantId = tenantId,
            InitialAdministratorGrantId = organization.InitialAdministratorGrantId,
            RowVersion = organization.RowVersion,
        };

    private static Task WriteAuditAsync(IAuditTrail audit, IDbContextTransaction transaction, string operation, HttpContext http,
        PlatformOrganizationDetail detail, CancellationToken token) =>
        audit.AppendAsync(transaction.GetDbTransaction(), new AuditEffect(operation, Actor(http), detail.TenantId,
            null, ResourceKind, detail.OrganizationId) { ResourceVersion = VersionOf(detail.RowVersion) }, token);

    private static string? NameOf(string? value)
    {
        string? name = value?.Trim();
        return name is { Length: > 0 and <= 200 } && !name.Any(char.IsControl) ? name : null;
    }

    private static IResult Respond(HttpContext http, PlatformOrganizationDetail detail, bool created = false)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.ETag = TagOf(detail.RowVersion);
        return created
            ? Results.Created($"{http.Request.PathBase}{PlatformOrganizationAccess.Route}/{detail.OrganizationId}", detail)
            : Results.Ok(detail);
    }

    private static ApiProblem? RequireVersion(HttpContext http, string expected) => http.Request.Headers.IfMatch switch
    {
        { Count: 0 } => new(StatusCodes.Status428PreconditionRequired),
        [{ } version] when version == expected => null,
        _ => new(StatusCodes.Status412PreconditionFailed, "stale_version"),
    };

    private static string VersionOf(byte[] version) => Base64Url.EncodeToString(version);
    private static string TagOf(byte[] version) => $"\"{VersionOf(version)}\"";
    private static Guid Actor(HttpContext http) => Guid.Parse(http.User.FindFirstValue(SessionClaimTypes.AccountId)!);
    private static ApiProblem Conflict(string code) => new(StatusCodes.Status409Conflict, code);
    private static ApiProblem Unavailable() => new(StatusCodes.Status404NotFound, "resource_unavailable");
    private static ApiProblem InvalidRequest() => new(StatusCodes.Status400BadRequest, "invalid_request");
    private static ApiProblem FreshMfaRequired() => new(StatusCodes.Status403Forbidden, "fresh_mfa_required");
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CreatePlatformOrganization(string? OrganizationType, string? DisplayName);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record UpdatePlatformOrganization(string? DisplayName);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record AssignInitialOrganizationAdmin(Guid AccountId, Guid? NominationEvidenceId);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record SuspendOrganization(string? SuspensionKind, Guid DecisionReference);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ReactivateOrganization(Guid DecisionReference);

internal sealed class PlatformOrganizationDetail
{
    public Guid OrganizationId { get; init; }
    public required string OrganizationType { get; init; }
    public required string DisplayName { get; init; }
    public required string AccessState { get; init; }
    public string? SuspensionKind { get; init; }
    public DateTimeOffset StateEffectiveAt { get; init; }
    public Guid? TenantId { get; init; }
    public Guid? InitialAdministratorGrantId { get; init; }

    internal required byte[] RowVersion { get; init; }
}
