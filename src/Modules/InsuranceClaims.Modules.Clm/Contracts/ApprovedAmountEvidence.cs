using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Clm.Contracts;

/// <summary>Confirms the initial authorized insurer amount, evidence and known financial basis.</summary>
public interface IApprovedAmountEvidence
{
    Task<bool> IsVerifiedAsync(InsurerContext actor, Guid referralId, int claimVersionNumber, decimal amountRials,
        Guid evidenceDocumentId, Guid evidenceVersionId, DbTransaction transaction, CancellationToken cancellationToken);
}
