using System.Data.Common;

namespace InsuranceClaims.Modules.Case.Contracts;

public sealed record AudienceGrant(Guid CaseId, Guid PartyId, Guid AccountId, Guid GrantId);

public interface ICaseAudience
{
    Task<Guid[]> EligibleCasesAsync(Guid tenantId, Guid? registeringAccount, Guid[]? candidates, DbTransaction? transaction, CancellationToken token);
    Task<AudienceGrant[]> CurrentAsync(Guid tenantId, string eventType, Guid? accountId,
        DbTransaction? transaction, CancellationToken token);
}
