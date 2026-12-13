using System.Data.Common;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Aud.Writing;

/// <summary>
/// The only writer of audit records. It adds and never changes: the database refuses updates and
/// deletes with a trigger.
/// </summary>
internal sealed class AuditTrail(IServiceProvider services, IHttpContextAccessor http, TimeProvider clock)
    : IAuditTrail, IAuditHistory, IDisclosureAudit, IResourceActivity
{
    private const string PolicyVersion = "1";
    private const string AnonymousCaller = "AnonymousCaller";

    public async Task AppendAsync(DbTransaction transaction, AuditEffect effect, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(effect);

        EnsureOwnTenant(effect);

        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The transaction of the effect has already ended.");
        await using AudDbContext database = AudDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);

        database.Add(Envelope("A", effect));
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task RecordDisclosureAsync(AuditEffect disclosure, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(disclosure);
        EnsureOwnTenant(disclosure);

        // Committed on its own, so it exists whatever happens to the answer afterwards.
        AudDbContext database = services.GetRequiredService<AudDbContext>();
        database.Add(Envelope("B", disclosure));
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> HasRecordAsync(
        DbTransaction transaction, string actionCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The transaction has already ended.");
        await using AudDbContext database = AudDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);

        // Past the tenant filter on purpose: the answer is yes or no, and no record is returned.
        return await database.AuditEnvelopes.IgnoreQueryFilters()
            .AnyAsync(x => x.ActionCode == actionCode, cancellationToken);
    }

    public async Task RecordRefusalAsync(AuditRefusal refusal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        AudDbContext database = services.GetRequiredService<AudDbContext>();

        // No tenant: a refused caller has not been shown to belong to one, and none is guessed.
        database.Add(Envelope(
            "C", "SecurityEvent", refusal.ActionCode, refusal.OutcomeCode, refusal.ActorAccountId,
            null, null, null, null, null));
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ResourceActivity>> ReadAsync(
        string resourceKind, Guid resourceId, int offset, int limit, CancellationToken cancellationToken)
    {
        if (services.GetService<ICurrentTenant>()?.Context is not TenantContext tenant)
        {
            return [];
        }

        AudDbContext database = services.GetRequiredService<AudDbContext>();
        return await database.AuditEnvelopes.AsNoTracking()
            .Where(x => x.OwnerTenantId == tenant.TenantId && x.ResourceKind == resourceKind
                && x.ResourceId == resourceId && x.EvidenceClass == "A" && x.AuditKind == "BusinessEffect")
            .OrderBy(x => x.OccurredAt).ThenBy(x => x.AuditEventId)
            .Skip(offset).Take(limit)
            .Select(x => new ResourceActivity(x.ActionCode, x.OccurredAt, x.ResourceVersion))
            .ToListAsync(cancellationToken);
    }

    /// <summary>A request acting in a tenant can only leave evidence in that tenant.</summary>
    private void EnsureOwnTenant(AuditEffect effect)
    {
        if (services.GetService<ICurrentTenant>()?.Context is TenantContext tenant
            && effect.OwnerTenantId != tenant.TenantId)
        {
            throw new InvalidOperationException(
                "Tenant isolation: an audit record outside the current tenant cannot be written.");
        }
    }

    private AuditEnvelope Envelope(string evidenceClass, AuditEffect effect) => Envelope(
        evidenceClass, effect.AuditKind, effect.ActionCode, effect.OutcomeCode, effect.ActorAccountId,
        effect.OwnerTenantId, effect.ActingOrganizationId, effect.ResourceKind, effect.ResourceId,
        effect.ResourceVersion, effect.ServiceActor);

    private AuditEnvelope Envelope(
        string evidenceClass,
        string kind,
        string action,
        string outcome,
        Guid? actor,
        Guid? tenant,
        Guid? organization,
        string? resourceKind,
        Guid? resourceId,
        string? resourceVersion,
        string? serviceActor = null) => new()
        {
            AuditEventId = Guid.NewGuid(),
            AuditKind = kind,
            EvidenceClass = evidenceClass,
            OperationId = Guid.NewGuid(),
            AttemptId = Guid.NewGuid(),
            ActorAccountId = actor,
            ServiceActor = actor is null ? serviceActor ?? AnonymousCaller : null,
            OwnerTenantId = tenant,
            ActingOrganizationId = organization,
            ResourceKind = resourceKind,
            ResourceId = resourceId,
            ResourceVersion = resourceVersion,
            ActionCode = action,
            OutcomeCode = outcome,
            EvidencePolicyVersion = PolicyVersion,
            CorrelationId = RequestCorrelation.Of(http.HttpContext),
            OccurredAt = clock.GetUtcNow(),
        };
}
