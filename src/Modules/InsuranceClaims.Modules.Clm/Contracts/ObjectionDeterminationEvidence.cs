using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Clm.Contracts;

/// <summary>Confirms specialized authority and evidence for the stated determination of an exact objection.</summary>
public interface IObjectionDeterminationEvidence
{
    Task<bool> IsVerifiedAsync(TenantContext actor, Guid referralId, Guid objectionId, string outcome,
        Guid evidenceDocumentId, Guid evidenceVersionId, DbTransaction transaction, CancellationToken cancellationToken);
}
