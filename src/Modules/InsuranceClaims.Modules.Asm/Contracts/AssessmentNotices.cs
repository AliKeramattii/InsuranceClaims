using System.Data.Common;

namespace InsuranceClaims.Modules.Asm.Contracts;

public interface IAssessmentNotices
{
    Task<Guid[]> VisibleAsync(string eventType, Guid tenantId, Guid accountId, bool office, Guid? source,
        DbTransaction? transaction, CancellationToken token);
}
