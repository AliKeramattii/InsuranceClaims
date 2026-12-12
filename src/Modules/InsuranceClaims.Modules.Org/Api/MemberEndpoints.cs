using System.Buffers.Text;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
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

/// <summary>
/// The members of the brokerage of the session. These tables have no tenant filter, so every query
/// here names the organization of the session: a member of another one is not found. Changes to one
/// brokerage's members run one at a time, under a lock held by the transaction that also writes their
/// audit records.
/// Contract: wwwroot/openapi/members.json in the host.
/// </summary>
internal static class MemberEndpoints
{
    internal const int DefaultPageSize = 50;
    internal const int MaxPageSize = 100;

    private const string IdempotencyKeyHeader = "Idempotency-Key";
    private const string ReplayedHeader = "Idempotency-Replayed";
    private const string Active = "Active";
    private const string Inactive = "Inactive";
    private const string Revoked = "Revoked";
    private const string Expired = "Expired";

    private const string AddOperation = "Member.Add";
    private const string ChangeRolesOperation = "Member.ChangeRoles";
    private const string DeactivateOperation = "Member.Deactivate";
    private const string GrantAction = "RoleGrant.Grant";
    private const string RevokeAction = "RoleGrant.Revoke";
    private const int ContractVersion = 1;
    private const string CreationScope = "member:new";
    private const string MembershipKind = "Membership";
    private const string GrantKind = "RoleGrant";
    private const int MaxLoginLength = 256;

    internal static void Map(RouteGroupBuilder members)
    {
        members.MapGet("", ListAsync)
            .WithName("ListMembers")
            .RequirePermission(TenantOperations.ReadMembers);
        members.MapGet("{membershipId:guid}", GetAsync)
            .WithName("GetMember")
            .RequirePermission(TenantOperations.ReadMembers);
        // Adding a member also gives roles, so it takes both rights.
        members.MapPost("", AddAsync)
            .WithName("AddMember")
            .RequirePermission(TenantOperations.ManageMembers)
            .RequirePermission(TenantOperations.AssignRoles);
        members.MapPut("{membershipId:guid}/roles", ChangeRolesAsync)
            .WithName("ChangeMemberRoles")
            .RequirePermission(TenantOperations.AssignRoles);
        members.MapPost("{membershipId:guid}/deactivate", DeactivateAsync)
            .WithName("DeactivateMember")
            .RequirePermission(TenantOperations.ManageMembers);
    }

    private static async Task<IResult> ListAsync(
        OrgDbContext database,
        ICurrentTenant tenant,
        IStaffAccountDirectory accounts,
        MembershipAuthorityReader authorityReader,
        TimeProvider clock,
        CancellationToken cancellationToken,
        int? page = null,
        int? pageSize = null)
    {
        int number = page ?? 1;
        int size = pageSize ?? DefaultPageSize;
        Dictionary<string, string[]> errors = [];
        // The upper bound keeps the number of rows to skip inside an int.
        if (number is < 1 or > 1_000_000)
        {
            errors["page"] = ["Must be 1 to 1000000."];
        }

        if (size is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = [$"Must be 1 to {MaxPageSize}."];
        }

        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        TenantContext actor = Required(tenant);
        Guid organizationId = actor.OrganizationId;
        IQueryable<Membership> mine = database.Memberships.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId);
        int total = await mine.CountAsync(cancellationToken);
        List<Membership> memberships = await mine
            .OrderBy(x => x.EffectiveFrom)
            .ThenBy(x => x.MembershipId)
            .Skip((number - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);

        ILookup<Guid, string> roles = await RolesOfAsync(
            database, organizationId, [.. memberships.Select(x => x.MembershipId)], clock.GetUtcNow(),
            cancellationToken);
        IReadOnlyDictionary<Guid, string> logins = await accounts.FindLoginsAsync(
            [.. memberships.Select(x => x.AccountId)], cancellationToken);

        MembershipAuthority authority = await authorityReader.ReadAsync(actor.MembershipId, cancellationToken);
        return Results.Ok(new MemberList(
            [.. memberships.Select(x => new MemberSummary(
                x.MembershipId, logins.GetValueOrDefault(x.AccountId), x.MembershipState,
                Sorted(roles[x.MembershipId])))],
            number, size, total,
            authority.Allows(TenantOperations.ManageMembers) && authority.Allows(TenantOperations.AssignRoles)));
    }

    private static async Task<IResult> GetAsync(
        Guid membershipId,
        HttpContext http,
        OrgDbContext database,
        ICurrentTenant tenant,
        IStaffAccountDirectory accounts,
        MembershipAuthorityReader authorityReader,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        TenantContext actor = Required(tenant);
        Guid organizationId = actor.OrganizationId;
        Membership? membership = await database.Memberships.AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.MembershipId == membershipId && x.OrganizationId == organizationId, cancellationToken);
        if (membership is null)
        {
            return NotFound();
        }

        SetETag(http, VersionOf(membership));
        MemberDetail detail = await DetailAsync(database, accounts, membership, clock.GetUtcNow(), cancellationToken);
        if (membership.AccountId == actor.AccountId || membership.MembershipState == Inactive
            || await HoldsAdministratorGrantAsync(database, membership, cancellationToken))
        {
            return Results.Ok(detail with { Actions = new MemberActions(false, false) });
        }

        MembershipAuthority authority = await authorityReader.ReadAsync(actor.MembershipId, cancellationToken);
        return Results.Ok(detail with
        {
            Actions = new MemberActions(
                membership.MembershipState == Active && authority.Allows(TenantOperations.AssignRoles),
                authority.Allows(TenantOperations.ManageMembers)),
        });
    }

    /// <summary>
    /// Adds an existing staff account to the brokerage. Repeating the request with the same
    /// Idempotency-Key returns what the first one returned and adds nothing.
    /// </summary>
    private static async Task<IResult> AddAsync(
        AddMemberRequest request,
        HttpContext http,
        OrgDbContext database,
        ICurrentTenant tenant,
        IStaffAccountDirectory accounts,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (http.Request.Headers[IdempotencyKeyHeader] is not [{ } key])
        {
            return new ApiProblem(StatusCodes.Status400BadRequest, "idempotency_key_required");
        }

        Dictionary<string, string[]> errors = [];
        string login = request.LoginIdentifier?.Trim() ?? string.Empty;
        if (login.Length is 0 or > MaxLoginLength || login.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            errors["loginIdentifier"] = [$"Must be 1 to {MaxLoginLength} characters without spaces."];
        }

        if (request.Roles is not { Count: > 0 } || !AreAssignable(request.Roles))
        {
            errors["roles"] = [$"Must be one or more of {string.Join(", ", AssignableRoles.All)}."];
        }

        if (key.Length is < 8 or > 128 || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            errors[IdempotencyKeyHeader] = ["Must be 8 to 128 ASCII letters, digits, hyphens or underscores."];
        }

        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        string[] roles = Sorted(request.Roles!);
        TenantContext actor = Required(tenant);
        IdempotencyScope scope = new(AddOperation, ContractVersion, actor, CreationScope, key);
        byte[] fingerprint = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { login = login.ToUpperInvariant(), roles }));

        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(database, actor.OrganizationId, cancellationToken);

        // Under the lock, so that the second of two identical requests finds what the first one stored.
        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } stored)
        {
            return await ReplayAsync(stored, fingerprint, roles, http, database, accounts, actor, cancellationToken);
        }

        // One answer for an unknown login and for an account that cannot be used.
        if (await accounts.FindActiveAccountAsync(login, cancellationToken) is not Guid accountId)
        {
            return await RefuseAsync(
                audit, actor, AddOperation, StatusCodes.Status422UnprocessableEntity, "account_not_eligible",
                cancellationToken);
        }

        if (accountId == actor.AccountId)
        {
            return await RefuseAsync(
                audit, actor, AddOperation, StatusCodes.Status403Forbidden, "own_membership_change_refused",
                cancellationToken);
        }

        // In any state: how a membership is recorded a second time is still open (Q-004).
        if (await database.Memberships.AnyAsync(
            x => x.AccountId == accountId && x.OrganizationId == actor.OrganizationId, cancellationToken))
        {
            return await RefuseAsync(
                audit, actor, AddOperation, StatusCodes.Status409Conflict, "membership_exists", cancellationToken);
        }

        DateTimeOffset now = clock.GetUtcNow();
        Membership membership = new()
        {
            MembershipId = Guid.NewGuid(),
            AccountId = accountId,
            OrganizationId = actor.OrganizationId,
            MembershipState = Active,
            EffectiveFrom = now,
        };
        database.Add(membership);
        await database.SaveChangesAsync(cancellationToken);
        List<Guid> grants = await GrantAsync(database, membership, roles, now, cancellationToken);

        DbTransaction shared = transaction.GetDbTransaction();
        string version = VersionOf(membership);
        await AppendAsync(
            audit, shared, actor, AddOperation, MembershipKind, membership.MembershipId, version, cancellationToken);
        foreach (Guid grant in grants)
        {
            await AppendAsync(audit, shared, actor, GrantAction, GrantKind, grant, null, cancellationToken);
        }

        IdempotencyReceipt receipt = new(fingerprint, MembershipKind, membership.MembershipId, version);
        if (!await ledger.TryRecordReceiptAsync(shared, scope, receipt, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "operation_in_progress");
        }

        MemberDetail body = await DetailAsync(database, accounts, membership, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Created(http, body, version);
    }

    /// <summary>The answer of the original addition, even if the member has changed since.</summary>
    private static async Task<IResult> ReplayAsync(
        IdempotencyReceipt receipt,
        byte[] fingerprint,
        string[] roles,
        HttpContext http,
        OrgDbContext database,
        IStaffAccountDirectory accounts,
        TenantContext actor,
        CancellationToken cancellationToken)
    {
        if (!CryptographicOperations.FixedTimeEquals(receipt.Fingerprint, fingerprint))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "idempotency_conflict");
        }

        Membership? membership = await database.Memberships.AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.MembershipId == receipt.EffectId && x.OrganizationId == actor.OrganizationId,
                cancellationToken);
        if (membership is null)
        {
            return NotFound();
        }

        IReadOnlyDictionary<Guid, string> logins =
            await accounts.FindLoginsAsync([membership.AccountId], cancellationToken);
        http.Response.Headers[ReplayedHeader] = "true";
        return Created(
            http,
            new MemberDetail(
                membership.MembershipId, logins.GetValueOrDefault(membership.AccountId), Active, roles,
                membership.EffectiveFrom, null),
            receipt.EffectVersion);
    }

    /// <summary>Needs If-Match with the ETag the caller read: 428 without it, 412 if it is out of date.</summary>
    private static async Task<IResult> ChangeRolesAsync(
        Guid membershipId,
        ChangeMemberRolesRequest request,
        HttpContext http,
        OrgDbContext database,
        ICurrentTenant tenant,
        IStaffAccountDirectory accounts,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.Roles is null || !AreAssignable(request.Roles))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["roles"] = [$"Must be a list of {string.Join(", ", AssignableRoles.All)}; it may be empty."],
            });
        }

        string[] wanted = Sorted(request.Roles);
        TenantContext actor = Required(tenant);
        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(database, actor.OrganizationId, cancellationToken);

        (Membership? membership, IResult? refusal) = await ChangeableAsync(
            database, audit, actor, membershipId, http, ChangeRolesOperation, cancellationToken);
        if (membership is null)
        {
            return refusal!;
        }

        if (membership.MembershipState != Active)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "membership_not_active");
        }

        DateTimeOffset now = clock.GetUtcNow();
        List<(MembershipRoleGrant Grant, string RoleType)> live =
            await LiveGrantsAsync(database, membership, cancellationToken);
        List<Guid> revoked = [];
        foreach ((MembershipRoleGrant grant, string roleType) in live)
        {
            if (AssignableRoles.All.Contains(roleType) && !wanted.Contains(roleType))
            {
                Revoke(grant, now);
                revoked.Add(grant.RoleGrantId);
            }
        }

        string[] missing = [.. wanted.Where(role => !live.Any(x => x.RoleType == role
            && x.Grant.GrantState == Active && (x.Grant.EffectiveUntil is null || now < x.Grant.EffectiveUntil)))];
        // Every accepted change makes a new version, also one that changes no role.
        database.Entry(membership).Property(x => x.MembershipState).IsModified = true;
        if (!await TrySaveAsync(database, cancellationToken))
        {
            return Stale();
        }

        List<Guid> granted = await GrantAsync(database, membership, missing, now, cancellationToken);

        DbTransaction shared = transaction.GetDbTransaction();
        string version = VersionOf(membership);
        await AppendAsync(
            audit, shared, actor, ChangeRolesOperation, MembershipKind, membershipId, version, cancellationToken);
        foreach (Guid grant in revoked)
        {
            await AppendAsync(audit, shared, actor, RevokeAction, GrantKind, grant, null, cancellationToken);
        }

        foreach (Guid grant in granted)
        {
            await AppendAsync(audit, shared, actor, GrantAction, GrantKind, grant, null, cancellationToken);
        }

        MemberDetail body = await DetailAsync(database, accounts, membership, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetETag(http, version);
        return Results.Ok(body);
    }

    /// <summary>
    /// Ends the membership and revokes its roles. It takes effect on the member's next request, because
    /// every tenant request reads both again. Needs If-Match like every change.
    /// </summary>
    private static async Task<IResult> DeactivateAsync(
        Guid membershipId,
        HttpContext http,
        OrgDbContext database,
        ICurrentTenant tenant,
        IStaffAccountDirectory accounts,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        TenantContext actor = Required(tenant);
        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        await LockAsync(database, actor.OrganizationId, cancellationToken);

        (Membership? membership, IResult? refusal) = await ChangeableAsync(
            database, audit, actor, membershipId, http, DeactivateOperation, cancellationToken);
        if (membership is null)
        {
            return refusal!;
        }

        if (membership.MembershipState == Inactive)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "membership_not_active");
        }

        DateTimeOffset now = clock.GetUtcNow();
        List<Guid> revoked = [];
        foreach ((MembershipRoleGrant grant, _) in await LiveGrantsAsync(database, membership, cancellationToken))
        {
            Revoke(grant, now);
            revoked.Add(grant.RoleGrantId);
        }

        membership.MembershipState = Inactive;
        membership.EffectiveUntil = now;
        if (!await TrySaveAsync(database, cancellationToken))
        {
            return Stale();
        }

        DbTransaction shared = transaction.GetDbTransaction();
        string version = VersionOf(membership);
        await AppendAsync(
            audit, shared, actor, DeactivateOperation, MembershipKind, membershipId, version, cancellationToken);
        foreach (Guid grant in revoked)
        {
            await AppendAsync(audit, shared, actor, RevokeAction, GrantKind, grant, null, cancellationToken);
        }

        MemberDetail body = await DetailAsync(database, accounts, membership, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetETag(http, version);
        return Results.Ok(body);
    }

    /// <summary>
    /// The member of the session's brokerage that may be changed, or why not. Nobody changes their own
    /// membership, and one that holds the administrator role is out of reach (Q-042), so a brokerage
    /// cannot lose its administrator here.
    /// </summary>
    private static async Task<(Membership? Membership, IResult? Refusal)> ChangeableAsync(
        OrgDbContext database,
        IAuditTrail audit,
        TenantContext actor,
        Guid membershipId,
        HttpContext http,
        string operation,
        CancellationToken cancellationToken)
    {
        Membership? membership = await database.Memberships.SingleOrDefaultAsync(
            x => x.MembershipId == membershipId && x.OrganizationId == actor.OrganizationId, cancellationToken);
        if (membership is null)
        {
            return (null, NotFound());
        }

        if (membership.AccountId == actor.AccountId)
        {
            return (null, await RefuseAsync(
                audit, actor, operation, StatusCodes.Status403Forbidden, "own_membership_change_refused",
                cancellationToken));
        }

        if (await HoldsAdministratorGrantAsync(database, membership, cancellationToken))
        {
            return (null, await RefuseAsync(
                audit, actor, operation, StatusCodes.Status409Conflict, "administrator_change_not_supported",
                cancellationToken));
        }

        var ifMatch = http.Request.Headers.IfMatch;
        if (ifMatch.Count == 0)
        {
            return (null, new ApiProblem(StatusCodes.Status428PreconditionRequired));
        }

        // Exactly the one current strong tag; a wildcard, a weak tag or a list does not match.
        return ifMatch.Count == 1 && string.Equals(ifMatch[0], Quoted(VersionOf(membership)), StringComparison.Ordinal)
            ? (membership, null)
            : (null, Stale());
    }

    private static async Task<bool> HoldsAdministratorGrantAsync(
        OrgDbContext database, Membership membership, CancellationToken cancellationToken) =>
        (await LiveGrantsAsync(database, membership, cancellationToken))
        .Any(x => x.RoleType == RoleTypes.BrokerageAdmin);

    /// <summary>The grants of a membership that have not been revoked or expired, with their role types.</summary>
    private static async Task<List<(MembershipRoleGrant Grant, string RoleType)>> LiveGrantsAsync(
        OrgDbContext database, Membership membership, CancellationToken cancellationToken)
    {
        var rows = await (
            from grant in database.MembershipRoleGrants
            join role in database.OrganizationRoles on grant.RoleId equals role.RoleId
            where grant.MembershipId == membership.MembershipId
                && grant.OrganizationId == membership.OrganizationId
                && grant.GrantState != Revoked && grant.GrantState != Expired
            select new { Grant = grant, role.RoleTypeCode })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(x => (x.Grant, x.RoleTypeCode))];
    }

    private static async Task<List<Guid>> GrantAsync(
        OrgDbContext database,
        Membership membership,
        IReadOnlyList<string> roles,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        List<Guid> grants = [];
        foreach (string roleType in roles)
        {
            Guid roleId = await RoleDefinitions.EnsureRoleAsync(
                database, membership.OrganizationId, roleType, cancellationToken);
            MembershipRoleGrant grant = new()
            {
                RoleGrantId = Guid.NewGuid(),
                OrganizationId = membership.OrganizationId,
                MembershipId = membership.MembershipId,
                RoleId = roleId,
                GrantState = Active,
                EffectiveFrom = now,
            };
            database.Add(grant);
            grants.Add(grant.RoleGrantId);
        }

        await database.SaveChangesAsync(cancellationToken);
        return grants;
    }

    private static void Revoke(MembershipRoleGrant grant, DateTimeOffset now)
    {
        grant.GrantState = Revoked;
        grant.EffectiveUntil = now;
    }

    private static async Task<bool> TrySaveAsync(OrgDbContext database, CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    /// <summary>One change of a brokerage's members at a time, until the transaction ends.</summary>
    private static async Task LockAsync(
        OrgDbContext database, Guid organizationId, CancellationToken cancellationToken)
    {
        string resource = $"InsuranceClaims.Members:{organizationId:N}";
        await database.Database.ExecuteSqlAsync(
            $"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock
                @Resource = {resource}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51000, N'The member lock is held by another request.', 1;
            """,
            cancellationToken);
    }

    private static async Task<ILookup<Guid, string>> RolesOfAsync(
        OrgDbContext database,
        Guid organizationId,
        Guid[] membershipIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from grant in database.MembershipRoleGrants
            join role in database.OrganizationRoles on grant.RoleId equals role.RoleId
            where grant.OrganizationId == organizationId
                && membershipIds.Contains(grant.MembershipId)
                && grant.GrantState == Active
                && grant.EffectiveFrom != null && grant.EffectiveFrom <= now
                && (grant.EffectiveUntil == null || now < grant.EffectiveUntil)
                && role.RoleState == Active
            select new { grant.MembershipId, role.RoleTypeCode })
            .ToListAsync(cancellationToken);
        return rows.ToLookup(x => x.MembershipId, x => x.RoleTypeCode);
    }

    private static async Task<MemberDetail> DetailAsync(
        OrgDbContext database,
        IStaffAccountDirectory accounts,
        Membership membership,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ILookup<Guid, string> roles = await RolesOfAsync(
            database, membership.OrganizationId, [membership.MembershipId], now, cancellationToken);
        IReadOnlyDictionary<Guid, string> logins =
            await accounts.FindLoginsAsync([membership.AccountId], cancellationToken);
        return new MemberDetail(
            membership.MembershipId,
            logins.GetValueOrDefault(membership.AccountId),
            membership.MembershipState,
            Sorted(roles[membership.MembershipId]),
            membership.EffectiveFrom,
            membership.EffectiveUntil);
    }

    private static Task AppendAsync(
        IAuditTrail audit,
        DbTransaction transaction,
        TenantContext actor,
        string action,
        string resourceKind,
        Guid resourceId,
        string? version,
        CancellationToken cancellationToken) =>
        audit.AppendAsync(
            transaction,
            new AuditEffect(action, actor.AccountId, actor.TenantId, actor.OrganizationId, resourceKind, resourceId)
            {
                AuditKind = "SecurityAdministration",
                ResourceVersion = version,
            },
            cancellationToken);

    /// <summary>A refusal by a rule of this API is recorded; nothing has been changed when it is made.</summary>
    private static async Task<IResult> RefuseAsync(
        IAuditTrail audit,
        TenantContext actor,
        string operation,
        int status,
        string code,
        CancellationToken cancellationToken)
    {
        await audit.RecordRefusalAsync(new AuditRefusal(operation, code, actor.AccountId), cancellationToken);
        return new ApiProblem(status, code);
    }

    private static bool AreAssignable(IReadOnlyList<string> roles) =>
        roles.All(role => role is not null && AssignableRoles.All.Contains(role));

    private static string[] Sorted(IEnumerable<string> roles) =>
        [.. roles.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    private static TenantContext Required(ICurrentTenant tenant) =>
        tenant.Context ?? throw new InvalidOperationException("The endpoint ran without a tenant context.");

    private static string VersionOf(Membership membership) => Base64Url.EncodeToString(membership.RowVersion);

    private static string Quoted(string version) => $"\"{version}\"";

    private static void SetETag(HttpContext http, string version) => http.Response.Headers.ETag = Quoted(version);

    private static IResult Created(HttpContext http, MemberDetail body, string version)
    {
        SetETag(http, version);
        return Results.Created($"/api/members/{body.MembershipId}", body);
    }

    /// <summary>The same answer for a missing member and for one of another brokerage.</summary>
    private static ApiProblem NotFound() => new(StatusCodes.Status404NotFound, "member_not_found");

    private static ApiProblem Stale() => new(StatusCodes.Status412PreconditionFailed);
}
