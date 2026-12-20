using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal sealed class NotificationAudience(OrgDbContext database, IStaffAccountDirectory accounts, TimeProvider clock)
    : INotificationAudience
{
    public async Task<TenantContext[]> StaffAsync(Guid tenantId, TenantOperation[] required,
        DbTransaction transaction, CancellationToken token)
    {
        await using var db = OrgDbContext.Create(transaction.Connection!);
        await db.Database.UseTransactionAsync(transaction, token);
        var now = clock.GetUtcNow();
        var candidates = await (
            from tenant in db.BrokerageTenants
            join owner in db.Organizations on tenant.OrganizationId equals owner.OrganizationId
            join member in db.Memberships on owner.OrganizationId equals member.OrganizationId
            where tenant.TenantId == tenantId && owner.AccessState == "Active" && member.MembershipState == "Active"
                && member.EffectiveFrom <= now && (member.EffectiveUntil == null || member.EffectiveUntil > now)
            select new TenantContext(member.AccountId, member.MembershipId, owner.OrganizationId, tenantId)).ToArrayAsync(token);
        var reader = new MembershipAuthorityReader(db, clock);
        List<TenantContext> result = [];
        foreach (var member in candidates)
        {
            var authority = await reader.ReadAsync(member.MembershipId, token);
            if (required.Length > 0 && required.All(authority.Allows)
                && await accounts.HasAnyActiveStaffAsync([member.AccountId], transaction, token)) result.Add(member);
        }
        return result.ToArray();
    }

    public async Task<bool> CanReadAsync(TenantContext member, TenantOperation[] required, bool mfa, CancellationToken token)
    {
        var authority = await new MembershipAuthorityReader(database, clock).ReadAsync(member.MembershipId, token);
        return required.Length > 0 && (!authority.RequiresMfa || mfa) && required.All(authority.Allows);
    }
}
