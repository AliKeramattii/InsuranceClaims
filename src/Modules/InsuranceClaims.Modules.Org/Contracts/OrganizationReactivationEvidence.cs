using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>Verifies a decision under the approved recovery policy for the current suspension.</summary>
public interface IOrganizationReactivationEvidence
{
    Task<bool> IsVerifiedAsync(Guid decisionReference, Guid organizationId, string organizationVersion,
        string suspensionKind, Guid actorAccountId, DbTransaction transaction, CancellationToken token);
}
