using System.Data.Common;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Aud.Reading;

internal sealed class MembershipRoleGrantAudit : IMembershipRoleGrantAudit
{
    private const string RevokeAction = "RoleGrant.Revoke";

    public async Task<IReadOnlyDictionary<Guid, RoleGrantEvidence>> ReadAsync(DbTransaction transaction,
        Guid organizationId, Guid? tenantId, Guid[] roleGrantIds, CancellationToken token)
    {
        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("Role grant evidence requires an open transaction.");
        await using AudDbContext database = AudDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, token);

        // Only actions that actually write or revoke a role grant qualify. Permission-link changes can name
        // the same grant without creating it.
        var events = await database.AuditEnvelopes.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.EvidenceClass == "A" && x.OwnerTenantId == tenantId
                && x.ResourceId.HasValue && roleGrantIds.Contains(x.ResourceId.Value)
                && ((x.ResourceKind == "RoleGrant" && x.AuditKind == "SecurityAdministration"
                        && x.ActingOrganizationId == organizationId
                        && (x.ActionCode == "RoleGrant.Grant" || x.ActionCode == RevokeAction
                            || x.ActionCode == "Bootstrap.FirstBrokerageAdmin" || x.ActionCode == "Bootstrap.BrokerRoleGrant"))
                    || (x.ResourceKind == "MembershipRoleGrant" && x.AuditKind == "BusinessEffect"
                        && x.ActingOrganizationId == null && x.ActionCode == "PlatformOrganization.GrantInitialAdminRole")))
            .OrderBy(x => x.OccurredAt).ThenBy(x => x.AuditEventId)
            .Select(x => new { RoleGrantId = x.ResourceId!.Value, x.ActionCode, x.OccurredAt, x.ActorAccountId, x.ServiceActor })
            .ToListAsync(token);

        return events.GroupBy(x => x.RoleGrantId).ToDictionary(x => x.Key, group =>
        {
            var grant = group.FirstOrDefault(x => x.ActionCode != RevokeAction);
            var revocation = group.LastOrDefault(x => x.ActionCode == RevokeAction);
            return new RoleGrantEvidence(
                grant is null ? null : new(grant.OccurredAt, grant.ActorAccountId, grant.ServiceActor),
                revocation is null ? null : new(revocation.OccurredAt, revocation.ActorAccountId, revocation.ServiceActor));
        });
    }
}
