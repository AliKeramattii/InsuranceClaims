using System.Data.Common;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>Ends the organization's staff sessions inside the transaction that suspends it.</summary>
public interface IOrganizationSessions
{
    Task RevokeAsync(Guid organizationId, DateTimeOffset revokedAt, DbTransaction transaction, CancellationToken token);
}
