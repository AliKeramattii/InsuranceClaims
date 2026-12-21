using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Clm.Contracts;

/// <summary>Confirms the initial authorized insurer amount, evidence and known financial basis.</summary>
public interface IApprovedAmountEvidence
{
    Task<bool> IsVerifiedAsync(InsurerContext actor, Guid referralId, int claimVersionNumber, decimal amountRials,
        Guid evidenceDocumentId, Guid evidenceVersionId, DbTransaction transaction, CancellationToken cancellationToken);
}

public sealed record VerifiedShare(Guid PartyId, decimal AmountRials, Guid EvidenceId, Guid EvidenceVersionId);

// A multi-recipient decision must be resolved from the signed decision, not from payee IDs in a client form.
// Verify scope, coverage, identity and independent entitlement evidence for every party.
// Null means indeterminate. A single-recipient verifier must reject any split decision.
public interface IAllocatedAmountEvidence : IApprovedAmountEvidence
{
    Task<IReadOnlyList<VerifiedShare>?> ResolveAsync(InsurerContext actor, Guid referralId, int claimVersion,
        decimal amountRials, Guid documentId, Guid documentVersionId, DbTransaction transaction, CancellationToken token);
}

public interface ICurrentRecipientEvidence
{
    Task<bool> VerifyAsync(TenantContext actor, Guid caseId, Guid requestId, int decisionVersion,
        VerifiedShare share, DbTransaction transaction, CancellationToken token);
}
