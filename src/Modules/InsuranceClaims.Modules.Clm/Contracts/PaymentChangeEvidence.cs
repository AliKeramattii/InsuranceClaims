using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Clm.Contracts;

public sealed record PaymentChangeEvidenceScope(Guid CaseId, Guid RequestId, Guid PaymentId, int CurrentVersion,
    string Operation, decimal PreviousAmountRials, DateOnly PreviousPaymentDate, decimal AmountRials, DateOnly PaymentDate,
    Guid EvidenceDocumentId, Guid EvidenceVersionId);

/// <summary>Confirms authorization and evidence for a correction or void of the specific current payment version.</summary>
public interface IPaymentChangeEvidence
{
    Task<bool> IsVerifiedAsync(TenantContext actor, PaymentChangeEvidenceScope scope, DbTransaction transaction,
        CancellationToken cancellationToken);
}
