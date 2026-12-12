using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>
/// Sets up the first brokerage and its administrator (ADR-254). Used only by the one-time bootstrap
/// command; there is no endpoint for it. Every call writes in the transaction it is given.
/// </summary>
public interface IFirstBrokerage
{
    /// <summary>True if anyone was ever granted the brokerage administrator role, even if revoked since.</summary>
    Task<bool> HasAdministratorAsync(DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>The brokerage, its tenant, the account's membership and the administrator role.</summary>
    Task<NewBrokerage> CreateAsync(
        DbTransaction transaction, Guid accountId, string displayName, CancellationToken cancellationToken);

    /// <summary>
    /// A separate grant of the broker role with reading, creating and updating draft cases, because
    /// being an administrator gives no case access. Returns the identifier of the grant.
    /// </summary>
    Task<Guid> GrantBrokerCaseAccessAsync(
        DbTransaction transaction, NewBrokerage brokerage, CancellationToken cancellationToken);

    /// <summary>
    /// Gives the administrator role the account holds the rights to read and manage members and to
    /// assign roles, in every brokerage where the account is an administrator now. Empty if it is one
    /// nowhere. Rights already held are left as they are.
    /// </summary>
    Task<IReadOnlyList<AdministratorGrant>> GrantMemberAdministrationAsync(
        DbTransaction transaction, Guid accountId, CancellationToken cancellationToken);
}

/// <param name="RoleGrantId">The administrator grant whose role carries the rights.</param>
/// <param name="Added">False if the role already held all of them.</param>
public sealed record AdministratorGrant(Guid OrganizationId, Guid TenantId, Guid RoleGrantId, bool Added);

public sealed record NewBrokerage(Guid OrganizationId, Guid TenantId, Guid MembershipId, Guid AdminGrantId);
