using System.Data.Common;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>Ends organization staff sessions in the transaction that withdraws their scope.</summary>
public interface IOrganizationSessions
{
    Task RevokeAsync(Guid organizationId, DateTimeOffset revokedAt, DbTransaction transaction, CancellationToken token);

    Task RevokeMembershipAsync(Guid organizationId, Guid membershipId, DateTimeOffset revokedAt,
        DbTransaction transaction, CancellationToken token);
}
