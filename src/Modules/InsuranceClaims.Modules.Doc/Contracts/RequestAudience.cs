using System.Data.Common;

namespace InsuranceClaims.Modules.Doc.Contracts;

public sealed record AddressedItem(Guid RequestId, Guid CaseId, Guid PartyId);
public sealed record ReviewedResponse(Guid CaseId, Guid PartyId, Guid GrantId, Guid AccountId, Guid VersionId);

public interface IRequestAudience
{
    Task<ReviewedResponse[]> ReviewedAsync(Guid tenantId, Guid? versionId, Guid? accountId,
        DbTransaction? transaction, CancellationToken token);
    Task<AddressedItem[]> OpenAsync(Guid tenantId, Guid? requestId, DbTransaction? transaction, CancellationToken token);
}
