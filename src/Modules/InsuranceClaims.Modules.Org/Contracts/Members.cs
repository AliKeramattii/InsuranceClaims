using System.Text.Json.Serialization;

namespace InsuranceClaims.Modules.Org.Contracts;

// The bodies of /api/members. Contract: wwwroot/openapi/members.json in the host.

/// <param name="LoginIdentifier">The login of an existing staff account.</param>
/// <param name="Roles">One or more of <see cref="AssignableRoles"/>.</param>
public sealed record AddMemberRequest(string? LoginIdentifier, IReadOnlyList<string>? Roles);

/// <summary>
/// A new staff account that becomes a member at once. A class, so that formatting it cannot print the number.
/// </summary>
public sealed class CreateMemberAccountRequest
{
    public string? LoginIdentifier { get; init; }

    /// <summary>The person's own mobile number. They prove it when they first sign in.</summary>
    public string? Mobile { get; init; }

    /// <summary>One or more of <see cref="AssignableRoles"/>.</summary>
    public IReadOnlyList<string>? Roles { get; init; }
}

/// <summary>
/// The member with a temporary password, which is shown only in this answer and stored nowhere in
/// clear. A class, so that formatting it cannot print the password.
/// </summary>
public sealed class MemberCredential(MemberDetail member, string? temporaryPassword, DateTimeOffset? expiresAt)
{
    public MemberDetail Member { get; } = member;

    /// <summary>Null when a repeated request gets its answer again.</summary>
    public string? TemporaryPassword { get; } = temporaryPassword;

    public DateTimeOffset? ExpiresAt { get; } = expiresAt;
}

/// <param name="Roles">The assignable roles the member is to hold afterwards; empty takes all of them away.</param>
public sealed record ChangeMemberRolesRequest(IReadOnlyList<string>? Roles);

/// <param name="State">Active, Suspended or Inactive.</param>
public sealed record MemberSummary(
    Guid MembershipId, string? LoginIdentifier, string State, IReadOnlyList<string> Roles);

public sealed record MemberDetail(
    Guid MembershipId,
    string? LoginIdentifier,
    string State,
    IReadOnlyList<string> Roles,
    DateTimeOffset? EffectiveFrom,
    DateTimeOffset? EffectiveUntil,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MemberActions? Actions = null);

public sealed record MemberActions(bool CanChangeRoles, bool CanDeactivate, bool CanResetPassword = false);

public sealed record MemberList(IReadOnlyList<MemberSummary> Items, int Page, int PageSize, int Total, bool CanAdd);

/// <summary>
/// The roles the member API gives and takes. The administrator role is not one of them: who may grant
/// it, and up to where, is still open (Q-042).
/// </summary>
public static class AssignableRoles
{
    public static IReadOnlyList<string> All { get; } = [RoleTypes.Broker, RoleTypes.Operator, RoleTypes.Assessor];
}
