using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

/// <summary>What the roles of a brokerage hold, and how an organization's role records are found or made.</summary>
internal static class RoleDefinitions
{
    private const int PolicyVersion = 1;
    private const string Active = "Active";

    internal static IReadOnlyList<TenantOperation> MemberAdministration =>
        [TenantOperations.ReadMembers, TenantOperations.ManageMembers, TenantOperations.AssignRoles];

    internal static IReadOnlyList<TenantOperation> BrokerageSettingsAdministration =>
        [TenantOperations.ReadBranding, TenantOperations.ManageBranding, TenantOperations.PublishBranding,
            TenantOperations.ReadDomains, TenantOperations.ManageDomains];

    /// <summary>An assessor holds no case operation: a case is reached only through an offer or assignment.</summary>
    internal static IReadOnlyList<TenantOperation> Of(string assignableRole) => assignableRole switch
    {
        RoleTypes.Broker =>
        [
            .. CaseWork, TenantOperations.ResolveDuplicateCase, TenantOperations.RevokeAssignments,
            TenantOperations.ReviewReports, TenantOperations.ResolveAssessmentRounds, TenantOperations.OfferReassessment,
            TenantOperations.AssignReassessment,
            TenantOperations.ReadClaimDrafts, TenantOperations.ManageClaimDrafts,
        ],
        RoleTypes.Operator => [.. CaseWork, TenantOperations.ConfirmCaseReview],
        RoleTypes.Assessor =>
            [TenantOperations.RespondToAssessmentOffers, TenantOperations.WorkOnAssignments],
        _ => [],
    };

    /// <summary>What a broker and an operator both do on a case.</summary>
    private static IReadOnlyList<TenantOperation> CaseWork =>
    [
        TenantOperations.ReadCase, TenantOperations.CreateDraftCase, TenantOperations.UpdateDraftCase,
        TenantOperations.UpdateCaseDetails, TenantOperations.CorrectCaseRegistration, TenantOperations.ReadDocumentRequests,
        TenantOperations.ManageDocumentRequests, TenantOperations.ManageAssessmentOffers,
        TenantOperations.ReadAssessment,
    ];

    /// <summary>
    /// The organization's role of this type that holds exactly what <see cref="Of"/> says, or a new one.
    /// A role holding more or less is never given out. Saves what it adds.
    /// </summary>
    internal static Task<Guid> EnsureRoleAsync(
        OrgDbContext database, Guid organizationId, string roleType, CancellationToken cancellationToken) =>
        EnsureRoleAsync(database, organizationId, roleType, Of(roleType), cancellationToken);

    internal static async Task<Guid> EnsureRoleAsync(OrgDbContext database, Guid organizationId, string roleType,
        IReadOnlyList<TenantOperation> operations, CancellationToken cancellationToken)
    {
        string[] wanted = [.. operations.Select(x => $"{x.Code}|{x.ResourceKind}").Order(StringComparer.Ordinal)];

        List<Guid> candidates = await database.OrganizationRoles
            .Where(x => x.OrganizationId == organizationId && x.RoleTypeCode == roleType
                && x.RoleState == Active && x.RolePolicyVersion == PolicyVersion)
            .Select(x => x.RoleId)
            .ToListAsync(cancellationToken);
        foreach (Guid candidate in candidates)
        {
            var held = await (
                from link in database.RolePermissions
                join permission in database.Permissions on link.PermissionId equals permission.PermissionId
                where link.RoleId == candidate && link.RoleVersion == PolicyVersion
                    && (roleType == RoleTypes.InsuranceClaimsOperator || link.EffectiveUntil == null)
                select new { permission.OperationCode, permission.PermittedResourceKind })
                .ToListAsync(cancellationToken);
            if (held.Select(x => $"{x.OperationCode}|{x.PermittedResourceKind}").Order(StringComparer.Ordinal)
                .SequenceEqual(wanted, StringComparer.Ordinal))
            {
                return candidate;
            }
        }

        OrganizationRole role = new()
        {
            RoleId = Guid.NewGuid(),
            OrganizationId = organizationId,
            RoleTypeCode = roleType,
            RolePolicyVersion = PolicyVersion,
            RoleState = Active,
        };
        database.Add(role);
        await LinkAsync(database, organizationId, role.RoleId, PolicyVersion, operations, cancellationToken);
        await database.SaveChangesAsync(cancellationToken);
        return role.RoleId;
    }

    /// <summary>
    /// Links the operations to the role, defining each permission once per organization. True if the
    /// role gained anything. The caller saves.
    /// </summary>
    internal static async Task<bool> LinkAsync(
        OrgDbContext database,
        Guid organizationId,
        Guid roleId,
        int roleVersion,
        IReadOnlyList<TenantOperation> operations,
        CancellationToken cancellationToken)
    {
        bool added = false;
        foreach (TenantOperation operation in operations)
        {
            Permission? permission = await database.Permissions.SingleOrDefaultAsync(
                x => x.OrganizationId == organizationId && x.OperationCode == operation.Code
                    && x.PermittedResourceKind == operation.ResourceKind
                    && x.PermissionPolicyVersion == PolicyVersion,
                cancellationToken);
            if (permission is null)
            {
                permission = new Permission
                {
                    PermissionId = Guid.NewGuid(),
                    OrganizationId = organizationId,
                    OperationCode = operation.Code,
                    PermittedResourceKind = operation.ResourceKind,
                    PermissionPolicyVersion = PolicyVersion,
                };
                database.Add(permission);
            }

            RolePermission? link = await database.RolePermissions.SingleOrDefaultAsync(
                x => x.RoleId == roleId && x.PermissionId == permission.PermissionId && x.RoleVersion == roleVersion,
                cancellationToken);
            if (link is null)
            {
                database.Add(new RolePermission
                {
                    RolePermissionId = Guid.NewGuid(),
                    OrganizationId = organizationId,
                    RoleId = roleId,
                    PermissionId = permission.PermissionId,
                    RoleVersion = roleVersion,
                });
                added = true;
            }
            else if (link.EffectiveUntil is not null)
            {
                link.EffectiveUntil = null;
                added = true;
            }
        }

        return added;
    }
}
