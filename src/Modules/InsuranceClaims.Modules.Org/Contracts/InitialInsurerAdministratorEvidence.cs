using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>Confirms a current company nomination and independent approval for this account and organization version.</summary>
public interface IInitialInsurerAdministratorEvidence
{
    Task<bool> IsVerifiedAsync(Guid evidenceId, Guid organizationId, string organizationVersion, Guid candidateAccountId,
        Guid appointingAccountId, DbTransaction transaction, CancellationToken cancellationToken);
}
