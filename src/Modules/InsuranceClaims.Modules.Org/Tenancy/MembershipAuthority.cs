using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

/// <summary>A permission in effect, with the type of the role it comes through.</summary>
internal sealed record HeldPermission(string RoleType, string OperationCode, string ResourceKind);

/// <summary>What a membership holds right now.</summary>
internal sealed record MembershipAuthority(
    IReadOnlyList<string> RoleTypes, IReadOnlyList<HeldPermission> Permissions)
{
    /// <summary>Roles that ADR-087 does not put in the MFA scope by themselves.</summary>
    private static readonly string[] PasswordOnlyRoles =
    [
        Contracts.RoleTypes.Broker,
        Contracts.RoleTypes.Operator,
        Contracts.RoleTypes.Assessor,
        Contracts.RoleTypes.InsuranceClaimsOperator,
    ];

    /// <summary>
    /// Operations known not to be sensitive. Full sensitive data, payments, granting sensitive rights
    /// and exceptional support require MFA; so does anything not listed here, until someone decides
    /// otherwise.
    /// </summary>
    private static readonly TenantOperation[] PasswordOnlyOperations =
        [
            TenantOperations.ReadCase, TenantOperations.CreateDraftCase, TenantOperations.UpdateDraftCase,
            // The same data class as a draft: names and mobile numbers of the case.
            TenantOperations.UpdateCaseDetails, TenantOperations.CorrectCaseRegistration,
            // Decided by the project lead: review, duplicates and document requests need no second factor.
            TenantOperations.ConfirmCaseReview, TenantOperations.ResolveDuplicateCase,
            TenantOperations.ReadDocumentRequests, TenantOperations.ManageDocumentRequests,
            // Decided by the project lead: assessment offers, work and review need no second factor.
            TenantOperations.ManageAssessmentOffers, TenantOperations.ReadAssessment,
            TenantOperations.OfferReassessment, TenantOperations.AssignReassessment,
            TenantOperations.RespondToAssessmentOffers, TenantOperations.WorkOnAssignments,
            TenantOperations.RevokeAssignments, TenantOperations.ResolveAssessmentRounds, TenantOperations.ReviewReports,
            TenantOperations.ReadClaimDrafts, TenantOperations.ManageClaimDrafts,
        ];

    internal bool Allows(TenantOperation operation) => Permissions.Any(held =>
        Matches(held, operation) && operation.RoleTypes.Contains(held.RoleType, StringComparer.Ordinal));

    internal bool AllowsAsInsurer(TenantOperation operation) => Permissions.Any(held =>
        held.RoleType is Contracts.RoleTypes.InsuranceClaimsOperator or Contracts.RoleTypes.InsuranceCompanyAdmin
        && Matches(held, operation) && operation.RoleTypes.Contains(held.RoleType, StringComparer.Ordinal));

    /// <summary>
    /// False only when there is at least one role and every role and permission is known to be
    /// outside the MFA scope. Administrators and unknown role types are always inside it.
    /// </summary>
    internal bool RequiresMfa =>
        RoleTypes.Count == 0
        || RoleTypes.Any(role => !PasswordOnlyRoles.Contains(role, StringComparer.Ordinal))
        || Permissions.Any(held => !PasswordOnlyOperations.Any(operation => Matches(held, operation)));

    private static bool Matches(HeldPermission held, TenantOperation operation) =>
        string.Equals(held.OperationCode, operation.Code, StringComparison.Ordinal)
        && string.Equals(held.ResourceKind, operation.ResourceKind, StringComparison.Ordinal);
}

/// <summary>
/// Reads the authority of a membership from the current records, so that revoking anything takes
/// effect on the next request. It does not check the membership itself; the tenant context does.
/// </summary>
internal sealed class MembershipAuthorityReader(OrgDbContext database, TimeProvider clock)
{
    private const string Active = "Active";

    internal async Task<MembershipAuthority> ReadAsync(Guid membershipId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();

        var roles =
            from grant in database.MembershipRoleGrants
            join role in database.OrganizationRoles on grant.RoleId equals role.RoleId
            where grant.MembershipId == membershipId
                && grant.GrantState == Active
                && grant.EffectiveFrom != null && grant.EffectiveFrom <= now
                && (grant.EffectiveUntil == null || now < grant.EffectiveUntil)
                && role.RoleState == Active
            select role;

        List<string> roleTypes = await roles.Select(role => role.RoleTypeCode).ToListAsync(cancellationToken);

        // A link counts only for the current version of the role definition.
        List<HeldPermission> permissions = await (
            from role in roles
            join link in database.RolePermissions on role.RoleId equals link.RoleId
            join permission in database.Permissions on link.PermissionId equals permission.PermissionId
            where link.RoleVersion == role.RolePolicyVersion
                && (link.EffectiveUntil == null || now < link.EffectiveUntil)
            select new HeldPermission(role.RoleTypeCode, permission.OperationCode, permission.PermittedResourceKind))
            .ToListAsync(cancellationToken);

        permissions.AddRange(await DelegationAuthority.ExecutionAsync(database, membershipId, now, cancellationToken));
        return new MembershipAuthority(roleTypes, permissions);
    }
}
