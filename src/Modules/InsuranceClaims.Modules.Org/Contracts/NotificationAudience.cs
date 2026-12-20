using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

public interface INotificationAudience
{
    Task<TenantContext[]> StaffAsync(Guid tenantId, TenantOperation[] required, DbTransaction transaction, CancellationToken token);
    Task<bool> CanReadAsync(TenantContext member, TenantOperation[] required, bool mfa, CancellationToken token);
}
