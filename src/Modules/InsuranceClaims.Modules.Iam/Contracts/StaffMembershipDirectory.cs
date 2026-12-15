using System.Data.Common;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// IAM may not depend on ORG, so it asks through this contract which memberships an account can
/// sign in with. ORG implements it from its current records.
/// </summary>
public interface IStaffMembershipDirectory
{
    /// <summary>Memberships that are active and in effect now, in an active organization.</summary>
    Task<IReadOnlyList<StaffMembership>> FindActiveAsync(
        Guid accountId, CancellationToken cancellationToken, Guid? organizationId = null);

    /// <summary>
    /// Whether the membership's current roles and permissions require the SMS code (ADR-087).
    /// True whenever that cannot be ruled out.
    /// </summary>
    Task<bool> RequiresMfaAsync(Guid membershipId, CancellationToken cancellationToken);

    /// <summary>The tenant an organization owns, for audit records; null if it owns none.</summary>
    Task<Guid?> FindTenantAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Checks current membership under the same transaction that issues its staff session.</summary>
    Task<bool> LockActiveAsync(Guid accountId, Guid membershipId, Guid organizationId,
        DateTimeOffset verifiedAt, DbTransaction transaction, CancellationToken token);
}

public sealed record StaffMembership(Guid MembershipId, Guid OrganizationId, string OrganizationName);
