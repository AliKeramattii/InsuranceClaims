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
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org.Api;

/// <summary>
/// Membership operations are scoped to the organization established by authorization.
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
    private const string CreateAccountOperation = "Member.CreateAccount";
    private const string ResetPasswordOperation = "Member.ResetPassword";
    private const string ChangeRolesOperation = "Member.ChangeRoles";
    private const string DeactivateOperation = "Member.Deactivate";
    private const string GrantAction = "RoleGrant.Grant";
    private const string RevokeAction = "RoleGrant.Revoke";
    private const int ContractVersion = 1;
    private const string CreationScope = "member:new";
    private const string MembershipKind = "Membership";
    private const string GrantKind = "RoleGrant";
    private const string AccountKind = "Account";
    private const int MaxLoginLength = 256;
    private const int MaxMobileLength = 64;

    internal static void Map(RouteGroupBuilder members, bool insurer = false)
    {
        Protect(members.MapGet("", ListAsync), "ListMembers", "ListInsurerMembers", TenantOperations.ReadMembers);
        Protect(members.MapGet("{membershipId:guid}", GetAsync), "GetMember", "GetInsurerMember", TenantOperations.ReadMembers);
        Protect(members.MapPost("", AddAsync), "AddMember", "AddInsurerMember", TenantOperations.ManageMembers, TenantOperations.AssignRoles);
        Protect(members.MapPost("accounts", CreateAccountAsync),
            "CreateMemberAccount", "CreateInsurerMemberAccount", TenantOperations.ManageMembers, TenantOperations.AssignRoles);
        Protect(members.MapPost("{membershipId:guid}/password-reset", ResetPasswordAsync),
            "ResetMemberPassword", "ResetInsurerMemberPassword", TenantOperations.ManageMembers);
        Protect(members.MapPut("{membershipId:guid}/roles", ChangeRolesAsync),
            "ChangeMemberRoles", "ChangeInsurerMemberRoles", TenantOperations.AssignRoles);
        Protect(members.MapPost("{membershipId:guid}/deactivate", DeactivateAsync),
            "DeactivateMember", "DeactivateInsurerMember", TenantOperations.ManageMembers);

        void Protect(RouteHandlerBuilder route, string brokerageName, string insurerName, params TenantOperation[] operations)
        {
            route.WithName(insurer ? insurerName : brokerageName);
            foreach (TenantOperation operation in operations)
            {
                if (insurer)
                {
                    route.RequireInsurerPermission(InsurerOperation(operation));
                }
                else
                {
                    route.RequirePermission(operation);
                }
            }
        }
    }

    private static async Task<IResult> ListAsync(
        HttpContext http,
        OrgDbContext database,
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

        MemberActor actor = Required(http);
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
        await AuditMemberReadAsync(http, actor, "List", organizationId, cancellationToken);
        return Results.Ok(new MemberList(
            [.. memberships.Select(x => new MemberSummary(
                x.MembershipId, logins.GetValueOrDefault(x.AccountId), x.MembershipState,
                Sorted(roles[x.MembershipId])))],
            number, size, total,
            actor.Allows(authority, TenantOperations.ManageMembers) && actor.Allows(authority, TenantOperations.AssignRoles)));
    }

    private static async Task<IResult> GetAsync(
        Guid membershipId,
        HttpContext http,
        OrgDbContext database,
        IStaffAccountDirectory accounts,
        MembershipAuthorityReader authorityReader,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        MemberActor actor = Required(http);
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
        await AuditMemberReadAsync(http, actor, "Read", membershipId, cancellationToken);
        if (membership.AccountId == actor.AccountId || membership.MembershipState == Inactive
            || await HoldsAdministratorGrantAsync(database, membership, cancellationToken))
        {
            return Results.Ok(detail with { Actions = new MemberActions(false, false) });
        }

        MembershipAuthority authority = await authorityReader.ReadAsync(actor.MembershipId, cancellationToken);
        return Results.Ok(detail with
        {
            Actions = new MemberActions(
                membership.MembershipState == Active && actor.Allows(authority, TenantOperations.AssignRoles),
                actor.Allows(authority, TenantOperations.ManageMembers),
                membership.MembershipState == Active && actor.Allows(authority, TenantOperations.ManageMembers)
                    && !await IsUsedElsewhereAsync(database, membership, cancellationToken)),
        });
    }

    /// <summary>An account that also works for another organization is not one organization's to reset (ADR-031).</summary>
    private static Task<bool> IsUsedElsewhereAsync(
        OrgDbContext database, Membership membership, CancellationToken cancellationToken) =>
        database.Memberships.AnyAsync(
            x => x.AccountId == membership.AccountId && x.OrganizationId != membership.OrganizationId
                && x.MembershipState != Inactive,
            cancellationToken);

    /// <summary>
    /// Adds an existing staff account to the brokerage. Repeating the request with the same
    /// Idempotency-Key returns what the first one returned and adds nothing.
    /// </summary>
    private static async Task<IResult> AddAsync(
        AddMemberRequest request,
        HttpContext http,
        OrgDbContext database,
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

        MemberActor actor = Required(http);
        string login = request.LoginIdentifier?.Trim() ?? string.Empty;
        Dictionary<string, string[]> errors = NewMemberErrors(login, request.Roles, key, actor);
        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        string[] roles = Sorted(request.Roles!);
        IdempotencyScope scope = new(AddOperation, ContractVersion, actor.AccountId, actor.OrganizationId, actor.TenantId,
            CreationScope, key);
        byte[] fingerprint = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { login = login.ToUpperInvariant(), roles }));

        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        await MembershipWriteLock.AcquireAsync(database, actor.OrganizationId, cancellationToken);
        if (!await RecheckInsurerAsync(http, database, actor, cancellationToken, TenantOperations.ManageMembers, TenantOperations.AssignRoles))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "permission_denied");
        }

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
        DbTransaction shared = transaction.GetDbTransaction();
        Membership membership = await JoinAsync(database, shared, audit, actor, accountId, roles, now, cancellationToken);
        string version = VersionOf(membership);
        IdempotencyReceipt receipt = new(fingerprint, MembershipKind, membership.MembershipId, version);
        if (!await ledger.TryRecordReceiptAsync(shared, scope, receipt, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "operation_in_progress");
        }

        MemberDetail body = await DetailAsync(database, accounts, membership, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Created(http, actor, body, body, version);
    }

    /// <summary>
    /// Creates a staff account and its membership together. The answer holds a temporary password, once:
    /// repeating the request with the same Idempotency-Key returns the member without it.
    /// </summary>
    private static async Task<IResult> CreateAccountAsync(
        CreateMemberAccountRequest request,
        HttpContext http,
        OrgDbContext database,
        IStaffAccountDirectory accounts,
        IStaffEnrollment enrollment,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (http.Request.Headers[IdempotencyKeyHeader] is not [{ } key])
        {
            return new ApiProblem(StatusCodes.Status400BadRequest, "idempotency_key_required");
        }

        MemberActor actor = Required(http);
        string login = request.LoginIdentifier?.Trim() ?? string.Empty;
        Dictionary<string, string[]> errors = NewMemberErrors(login, request.Roles, key, actor);
        string? phone = request.Mobile is { Length: > 0 and <= MaxMobileLength } ? enrollment.NormalizePhone(request.Mobile) : null;
        if (phone is null)
        {
            errors["mobile"] = ["Must be a mobile number, 09xxxxxxxxx or + and the country code."];
        }

        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        // Without a way to send the code nobody could ever sign in to the account.
        if (enrollment.MissingConfiguration.Count > 0)
        {
            return new ApiProblem(StatusCodes.Status503ServiceUnavailable, "authentication_unavailable");
        }

        string[] roles = Sorted(request.Roles!);
        IdempotencyScope scope = new(CreateAccountOperation, ContractVersion, actor.AccountId, actor.OrganizationId,
            actor.TenantId, CreationScope, key);
        byte[] fingerprint = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { login = login.ToUpperInvariant(), phone = enrollment.PhoneDigest(phone!), roles }));

        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        await MembershipWriteLock.AcquireAsync(database, actor.OrganizationId, cancellationToken);
        if (!await RecheckInsurerAsync(http, database, actor, cancellationToken, TenantOperations.ManageMembers, TenantOperations.AssignRoles))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "permission_denied");
        }

        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } stored)
        {
            return await ReplayAsync(stored, fingerprint, roles, http, database, accounts, actor, cancellationToken,
                member => new MemberCredential(member, null, null));
        }

        DbTransaction shared = transaction.GetDbTransaction();
        // One answer for a login in use and for the administrator's own number.
        if (await enrollment.CreateWithTemporaryPasswordAsync(shared, actor.AccountId, login, phone!, cancellationToken)
            is not { } password)
        {
            return await RefuseAsync(
                audit, actor, CreateAccountOperation, StatusCodes.Status409Conflict, "account_not_available",
                cancellationToken);
        }

        DateTimeOffset now = clock.GetUtcNow();
        await AppendAsync(
            audit, shared, actor, CreateAccountOperation, AccountKind, password.AccountId, null, cancellationToken);
        Membership membership = await JoinAsync(
            database, shared, audit, actor, password.AccountId, roles, now, cancellationToken);
        string version = VersionOf(membership);
        IdempotencyReceipt receipt = new(fingerprint, MembershipKind, membership.MembershipId, version);
        if (!await ledger.TryRecordReceiptAsync(shared, scope, receipt, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "operation_in_progress");
        }

        // The account is not committed yet, so its login is not read back through another connection.
        MemberDetail member = new(membership.MembershipId, login.ToLowerInvariant(), Active, roles, now, null);
        await transaction.CommitAsync(cancellationToken);
        return Created(http, actor, member, new MemberCredential(member, password.Value, password.ExpiresAt), version);
    }

    /// <summary>
    /// Gives a member a temporary password and ends all their sessions. Needs If-Match and a fresh code
    /// (ADR-030). The member's phone stays as it is, so the administrator cannot use the account.
    /// </summary>
    private static async Task<IResult> ResetPasswordAsync(
        Guid membershipId,
        HttpContext http,
        OrgDbContext database,
        IStaffAccountDirectory accounts,
        IStaffPasswordReset passwords,
        IFreshMfaEvidence mfa,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        MemberActor actor = Required(http);
        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        await MembershipWriteLock.AcquireAsync(database, actor.OrganizationId, cancellationToken);
        if (!await RecheckInsurerAsync(http, database, actor, cancellationToken, TenantOperations.ManageMembers))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "permission_denied");
        }

        (Membership? membership, IResult? refusal) = await ChangeableAsync(
            database, audit, actor, membershipId, http, ResetPasswordOperation, cancellationToken);
        if (membership is null)
        {
            return refusal!;
        }

        if (membership.MembershipState != Active)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "membership_not_active");
        }

        if (await IsUsedElsewhereAsync(database, membership, cancellationToken))
        {
            return await NotAvailableAsync();
        }

        if (!await mfa.IsValidAsync(http, ResetPasswordOperation, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }

        DbTransaction shared = transaction.GetDbTransaction();
        if (await passwords.IssueTemporaryAsync(shared, membership.AccountId, cancellationToken) is not { } password)
        {
            return await NotAvailableAsync();
        }

        await AppendAsync(
            audit, shared, actor, ResetPasswordOperation, AccountKind, membership.AccountId, null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetETag(http, VersionOf(membership));
        return Results.Ok(new MemberCredential(
            await DetailAsync(database, accounts, membership, clock.GetUtcNow(), cancellationToken),
            password.Value, password.ExpiresAt));

        Task<IResult> NotAvailableAsync() => RefuseAsync(
            audit, actor, ResetPasswordOperation, StatusCodes.Status409Conflict, "password_reset_not_available",
            cancellationToken);
    }

    private static Dictionary<string, string[]> NewMemberErrors(
        string login, IReadOnlyList<string>? roles, string key, MemberActor actor)
    {
        Dictionary<string, string[]> errors = [];
        if (login.Length is 0 or > MaxLoginLength || login.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            errors["loginIdentifier"] = [$"Must be 1 to {MaxLoginLength} characters without spaces."];
        }

        if (roles is not { Count: > 0 } || !AreAssignable(roles, actor))
        {
            errors["roles"] = [$"Must be one or more of {string.Join(", ", actor.AssignableRoles)}."];
        }

        if (key.Length is < 8 or > 128 || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            errors[IdempotencyKeyHeader] = ["Must be 8 to 128 ASCII letters, digits, hyphens or underscores."];
        }

        return errors;
    }

    /// <summary>Writes the membership, its roles and their audit records.</summary>
    private static async Task<Membership> JoinAsync(
        OrgDbContext database, DbTransaction shared, IAuditTrail audit, MemberActor actor, Guid accountId, string[] roles,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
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
        await AppendAsync(
            audit, shared, actor, AddOperation, MembershipKind, membership.MembershipId, VersionOf(membership),
            cancellationToken);
        foreach (Guid grant in grants)
        {
            await AppendAsync(audit, shared, actor, GrantAction, GrantKind, grant, null, cancellationToken);
        }

        return membership;
    }

    /// <summary>The answer of the original addition, even if the member has changed since.</summary>
    private static async Task<IResult> ReplayAsync(
        IdempotencyReceipt receipt,
        byte[] fingerprint,
        string[] roles,
        HttpContext http,
        OrgDbContext database,
        IStaffAccountDirectory accounts,
        MemberActor actor,
        CancellationToken cancellationToken,
        Func<MemberDetail, object>? shape = null)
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
        MemberDetail member = new(
            membership.MembershipId, logins.GetValueOrDefault(membership.AccountId), Active, roles,
            membership.EffectiveFrom, null);
        return Created(http, actor, member, shape?.Invoke(member) ?? member, receipt.EffectVersion);
    }

    /// <summary>Needs If-Match with the ETag the caller read: 428 without it, 412 if it is out of date.</summary>
    private static async Task<IResult> ChangeRolesAsync(
        Guid membershipId,
        ChangeMemberRolesRequest request,
        HttpContext http,
        OrgDbContext database,
        IStaffAccountDirectory accounts,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        MemberActor actor = Required(http);
        if (request.Roles is null || !AreAssignable(request.Roles, actor))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["roles"] = [$"Must be a list of {string.Join(", ", actor.AssignableRoles)}; it may be empty."],
            });
        }

        string[] wanted = Sorted(request.Roles);
        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        await MembershipWriteLock.AcquireAsync(database, actor.OrganizationId, cancellationToken);
        if (!await RecheckInsurerAsync(http, database, actor, cancellationToken, TenantOperations.AssignRoles))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "permission_denied");
        }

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
        if (!await HasFreshInsurerProofAsync(http, actor, "InsurerMember.ChangeRoles", cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }

        DateTimeOffset now = clock.GetUtcNow();
        List<(MembershipRoleGrant Grant, string RoleType)> live =
            await LiveGrantsAsync(database, membership, cancellationToken);
        List<Guid> revoked = [];
        foreach ((MembershipRoleGrant grant, string roleType) in live)
        {
            if (actor.AssignableRoles.Contains(roleType) && !wanted.Contains(roleType))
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
    /// Ends the membership, its roles and its sessions, so the member's next request is refused. Needs
    /// If-Match like every change.
    /// </summary>
    private static async Task<IResult> DeactivateAsync(
        Guid membershipId,
        HttpContext http,
        OrgDbContext database,
        IStaffAccountDirectory accounts,
        IOrganizationSessions sessions,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        MemberActor actor = Required(http);
        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        await MembershipWriteLock.AcquireAsync(database, actor.OrganizationId, cancellationToken);
        if (!await RecheckInsurerAsync(http, database, actor, cancellationToken, TenantOperations.ManageMembers))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "permission_denied");
        }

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
        if (!await HasFreshInsurerProofAsync(http, actor, "InsurerMember.Deactivate", cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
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
        await sessions.RevokeMembershipAsync(actor.OrganizationId, membershipId, now, shared, cancellationToken);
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
        MemberActor actor,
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
        .Any(x => x.RoleType is RoleTypes.BrokerageAdmin or RoleTypes.InsuranceCompanyAdmin);

    /// <summary>The grants of a membership that have not been revoked or expired, with their role types.</summary>
    private static async Task<List<(MembershipRoleGrant Grant, string RoleType)>> LiveGrantsAsync(
        OrgDbContext database, Membership membership, CancellationToken cancellationToken)
    {
        var rows = await (
            from grant in database.MembershipRoleGrants
            join role in database.OrganizationRoles on new { grant.OrganizationId, grant.RoleId }
                equals new { role.OrganizationId, role.RoleId }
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

    internal static async Task<ILookup<Guid, string>> RolesOfAsync(
        OrgDbContext database,
        Guid? organizationId,
        Guid[] membershipIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from grant in database.MembershipRoleGrants
            join role in database.OrganizationRoles on new { grant.OrganizationId, grant.RoleId }
                equals new { role.OrganizationId, role.RoleId }
            where (organizationId == null || grant.OrganizationId == organizationId)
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
        MemberActor actor,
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
        MemberActor actor,
        string operation,
        int status,
        string code,
        CancellationToken cancellationToken)
    {
        await audit.RecordRefusalAsync(new AuditRefusal(operation, code, actor.AccountId), cancellationToken);
        return new ApiProblem(status, code);
    }

    private static bool AreAssignable(IReadOnlyList<string> roles, MemberActor actor) =>
        roles.All(role => role is not null && actor.AssignableRoles.Contains(role));

    private static string[] Sorted(IEnumerable<string> roles) =>
        [.. roles.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    private static MemberActor Required(HttpContext http)
    {
        var services = http.RequestServices;
        if (services.GetRequiredService<ICurrentInsurer>().Context is { } insurer)
        {
            return new(insurer.AccountId, insurer.MembershipId, insurer.OrganizationId, null);
        }
        var tenant = services.GetRequiredService<ICurrentTenant>().Context
            ?? throw new InvalidOperationException("The member endpoint ran without organization authority.");
        return new(tenant.AccountId, tenant.MembershipId, tenant.OrganizationId, tenant.TenantId);
    }

    private static async Task<bool> RecheckInsurerAsync(HttpContext http, OrgDbContext database, MemberActor actor,
        CancellationToken token, params TenantOperation[] operations)
    {
        if (!actor.IsInsurer)
        {
            return true;
        }
        if (!await database.Organizations.FromSql($"""
            SELECT * FROM dbo.Org_Organization WITH (UPDLOCK, HOLDLOCK) WHERE OrganizationId = {actor.OrganizationId}
            """).AnyAsync(x => x.OrganizationType == "InsuranceCompany" && x.AccessState == Active, token))
        {
            return false;
        }
        var services = http.RequestServices;
        if (await services.GetRequiredService<InsurerContextAccessor>().FindCurrentAsync(actor.AccountId, actor.MembershipId, token)
            is not { } current || current.OrganizationId != actor.OrganizationId)
        {
            return false;
        }
        var authority = await services.GetRequiredService<MembershipAuthorityReader>().ReadAsync(actor.MembershipId, token);
        return operations.All(operation => authority.AllowsAsInsurer(InsurerOperation(operation)));
    }

    private static async Task<bool> HasFreshInsurerProofAsync(HttpContext http, MemberActor actor, string operation,
        CancellationToken token) =>
        !actor.IsInsurer || (http.RequestServices.GetService<IFreshMfaEvidence>() is { } mfa
            && await mfa.IsValidAsync(http, operation, token));

    private static async Task AuditMemberReadAsync(HttpContext http, MemberActor actor, string action, Guid resourceId,
        CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (actor.IsInsurer)
        {
            await http.RequestServices.GetRequiredService<IDisclosureAudit>().RecordDisclosureAsync(
                new AuditEffect($"InsurerMember.{action}", actor.AccountId, null, actor.OrganizationId,
                    action == "List" ? "Organization" : MembershipKind, resourceId) { AuditKind = "SensitiveAccess" }, token);
        }
    }

    private static string VersionOf(Membership membership) => Base64Url.EncodeToString(membership.RowVersion);

    private static string Quoted(string version) => $"\"{version}\"";

    private static void SetETag(HttpContext http, string version) => http.Response.Headers.ETag = Quoted(version);

    private static IResult Created(HttpContext http, MemberActor actor, MemberDetail member, object body, string version)
    {
        SetETag(http, version);
        return Results.Created($"{(actor.IsInsurer ? "/api/insurer/members" : "/api/members")}/{member.MembershipId}", body);
    }

    /// <summary>The same answer for a missing member and for one of another brokerage.</summary>
    private static ApiProblem NotFound() => new(StatusCodes.Status404NotFound, "member_not_found");

    private static ApiProblem Stale() => new(StatusCodes.Status412PreconditionFailed);

    private static TenantOperation InsurerOperation(TenantOperation operation) => operation.Code switch
    {
        "Member.Read" => TenantOperations.ReadInsurerMembers,
        "Member.Manage" => TenantOperations.ManageInsurerMembers,
        "Role.Assign" => TenantOperations.AssignInsurerMemberRoles,
        _ => throw new InvalidOperationException("Unexpected member administration operation."),
    };

    private sealed record MemberActor(Guid AccountId, Guid MembershipId, Guid OrganizationId, Guid? TenantId)
    {
        internal bool IsInsurer => TenantId is null;
        internal IReadOnlyList<string> AssignableRoles => IsInsurer ? [RoleTypes.InsuranceClaimsOperator] : Contracts.AssignableRoles.All;
        internal bool Allows(MembershipAuthority authority, TenantOperation operation) =>
            IsInsurer ? authority.AllowsAsInsurer(InsurerOperation(operation)) : authority.Allows(operation);
    }
}
