using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Doc.Contracts;

/// <summary>Confirms submission by the addressed party and authority to review that specific response.</summary>
public interface IDocumentRequestReviewEvidence
{
    Task<bool> IsVerifiedAsync(TenantContext reviewer, Guid caseId, Guid requestId, Guid itemId, Guid recipientPartyId,
        Guid documentId, Guid versionId, string outcome, DbTransaction transaction, CancellationToken cancellationToken);
}
