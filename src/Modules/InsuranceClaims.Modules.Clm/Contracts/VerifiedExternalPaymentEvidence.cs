using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Clm.Contracts;

public sealed record ExternalPaymentEvidenceScope(Guid CaseId, Guid RequestId, int ClaimVersionNumber,
    int ApprovedAmountVersion, Guid PayerOrganizationId, Guid RecipientPartyId, decimal AmountRials, DateOnly PaymentDate,
    Guid ReceiptDocumentId, Guid ReceiptVersionId);

/// <summary>Validates receipt identity and the entitlement to apply this payment entirely to the specified approved amount and recipient.</summary>
public interface IVerifiedExternalPaymentEvidence
{
    /// <summary>Returns a stable 32-byte payer-specific deduplication key only after verification of the full scope.</summary>
    Task<byte[]?> VerifyAsync(TenantContext actor, ExternalPaymentEvidenceScope scope, DbTransaction transaction,
        CancellationToken cancellationToken);
}
