using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>
/// The records the coordinating host keeps for a tenant operation: the idempotency receipt and the
/// outbox event (docs/21-API_AUDIT_ARCHITECTURE.md, IP-01). The writes join the transaction of the
/// effect, so they exist exactly when it does.
/// </summary>
public interface IOperationLedger
{
    /// <summary>The receipt already stored under this key in this scope, if there is one.</summary>
    Task<IdempotencyReceipt?> FindReceiptAsync(IdempotencyScope scope, CancellationToken cancellationToken);

    /// <summary>
    /// False if another request stored a receipt under the same scoped key first; the caller must
    /// then roll back. The database's unique index decides it, also between concurrent requests.
    /// </summary>
    Task<bool> TryRecordReceiptAsync(
        DbTransaction transaction,
        IdempotencyScope scope,
        IdempotencyReceipt receipt,
        CancellationToken cancellationToken);

    /// <summary>Adds the intent to publish an event. Nothing is sent here.</summary>
    Task EnqueueAsync(DbTransaction transaction, OutboxMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// What a key is unique within: the operation and its contract version, the real actor, the tenant and
/// acting organization, and the target (or, for a creation, the place it is created in).
/// </summary>
public sealed record IdempotencyScope(
    string OperationCode, int ContractVersion, Guid AccountId, Guid ActingOrganizationId, Guid? OwnerTenantId,
    string ResourceScope, string Key)
{
    public IdempotencyScope(string operationCode, int contractVersion, TenantContext actor, string resourceScope, string key)
        : this(operationCode, contractVersion, actor.AccountId, actor.OrganizationId, actor.TenantId, resourceScope, key)
    {
    }
}

/// <summary>The minimum needed to answer a repetition: a digest of the request and what it produced.</summary>
public sealed record IdempotencyReceipt(
    byte[] Fingerprint, string EffectKind, Guid EffectId, string EffectVersion);

/// <summary>References only; an event carries no case data.</summary>
public sealed record OutboxMessage(
    Guid OwnerTenantId, string SourceKind, Guid SourceId, long StreamVersion, string EventType);
