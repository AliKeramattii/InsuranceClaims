using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal static class DelegationAuthority
{
    internal static IQueryable<DelegationRole> ActiveRoles(OrgDbContext database, DateTimeOffset now) =>
        from grant in database.MembershipRoleGrants
        join role in database.OrganizationRoles on grant.RoleId equals role.RoleId
        join member in database.Memberships on grant.MembershipId equals member.MembershipId
        join organization in database.Organizations on grant.OrganizationId equals organization.OrganizationId
        where organization.AccessState == "Active" && member.MembershipState == "Active"
            && member.EffectiveFrom <= now && (member.EffectiveUntil == null || member.EffectiveUntil > now)
            && grant.GrantState == "Active" && grant.EffectiveFrom <= now
            && (grant.EffectiveUntil == null || grant.EffectiveUntil > now) && role.RoleState == "Active"
        select new DelegationRole
        {
            RoleGrantId = grant.RoleGrantId, OrganizationId = member.OrganizationId, MembershipId = member.MembershipId,
            AccountId = member.AccountId, RoleType = role.RoleTypeCode, RoleVersion = role.RolePolicyVersion,
            MemberUntil = member.EffectiveUntil, RoleUntil = grant.EffectiveUntil,
        };

    internal static IQueryable<ActiveDelegation> ActiveBindings(OrgDbContext database, DateTimeOffset now) =>
        from delegation in database.AuthorityDelegations.AsNoTracking()
        join role in ActiveRoles(database, now) on delegation.GranteeRoleGrantId equals role.RoleGrantId
        join permission in database.Permissions on delegation.PermissionId equals permission.PermissionId
        where delegation.RevokedAt == null && delegation.EffectiveFrom <= now && delegation.EffectiveUntil > now
            && delegation.GranteeRoleVersion == role.RoleVersion && permission.DelegationEligible
        select new ActiveDelegation
        {
            Id = delegation.DelegationId, OrganizationId = delegation.OrganizationId, PermissionId = delegation.PermissionId,
            SourceId = delegation.SourceDelegationId, MayDelegate = delegation.MayDelegate, Until = delegation.EffectiveUntil,
            RoleType = role.RoleType, MembershipId = role.MembershipId, AccountId = role.AccountId, MemberUntil = role.MemberUntil,
            RoleUntil = role.RoleUntil, Operation = permission.OperationCode, ResourceKind = permission.PermittedResourceKind,
        };

    internal static IQueryable<ActiveDelegation> EffectiveBindings(OrgDbContext database, DateTimeOffset now)
    {
        var active = ActiveBindings(database, now);
        return active.Where(grant => grant.SourceId == null || active.Any(source => source.Id == grant.SourceId
            && source.OrganizationId == grant.OrganizationId && source.PermissionId == grant.PermissionId
            && source.MayDelegate && source.SourceId == null
            && (source.RoleType == RoleTypes.BrokerageAdmin || source.RoleType == RoleTypes.InsuranceCompanyAdmin)));
    }

    internal static async Task<List<HeldPermission>> ExecutionAsync(
        OrgDbContext database, Guid membershipId, DateTimeOffset now, CancellationToken token)
    {
        List<HeldPermission> permissions = await EffectiveBindings(database, now)
            .Where(x => x.MembershipId == membershipId && !x.MayDelegate)
            .Select(x => new HeldPermission(x.RoleType, x.Operation, x.ResourceKind)).ToListAsync(token);
        return permissions.FindAll(DelegationPermissions.AllowsExecution);
    }
}

internal sealed class DelegationRole
{
    public Guid RoleGrantId { get; init; }
    public Guid OrganizationId { get; init; }
    public Guid MembershipId { get; init; }
    public Guid AccountId { get; init; }
    public required string RoleType { get; init; }
    public int RoleVersion { get; init; }
    public DateTimeOffset? MemberUntil { get; init; }
    public DateTimeOffset? RoleUntil { get; init; }
}

internal sealed class ActiveDelegation
{
    public Guid Id { get; init; }
    public Guid OrganizationId { get; init; }
    public Guid PermissionId { get; init; }
    public Guid? SourceId { get; init; }
    public bool MayDelegate { get; init; }
    public DateTimeOffset Until { get; init; }
    public required string RoleType { get; init; }
    public Guid MembershipId { get; init; }
    public Guid AccountId { get; init; }
    public DateTimeOffset? MemberUntil { get; init; }
    public DateTimeOffset? RoleUntil { get; init; }
    public required string Operation { get; init; }
    public required string ResourceKind { get; init; }
}
