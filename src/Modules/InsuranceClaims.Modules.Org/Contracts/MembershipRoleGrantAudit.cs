using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>Committed grant and revocation evidence for role grants already scoped and authorized by ORG.</summary>
public interface IMembershipRoleGrantAudit
{
    Task<IReadOnlyDictionary<Guid, RoleGrantEvidence>> ReadAsync(DbTransaction transaction,
        Guid organizationId, Guid? tenantId, Guid[] roleGrantIds, CancellationToken token);
}

public sealed record RoleGrantEvidence(RoleGrantAuditEvent? Grant, RoleGrantAuditEvent? Revocation);

public sealed record RoleGrantAuditEvent(DateTimeOffset OccurredAt, Guid? ActorAccountId, string? ServiceActor);
