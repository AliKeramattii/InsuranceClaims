using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Host.Persistence;

internal sealed class OperationLedger(IServiceProvider services, TimeProvider clock) : IOperationLedger
{
    private const string UniqueKey = "UX_Ops_TechnicalReceipt_ScopedKey";
    private const string Pending = "Pending";

    internal const string InternalDelivery = "Internal";

    public async Task<IdempotencyReceipt?> FindReceiptAsync(
        IdempotencyScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var receipts = services.GetRequiredService<OperationsDbContext>().TechnicalReceipts.AsNoTracking();
        if (scope.OwnerTenantId is null)
        {
            var insurer = services.GetRequiredService<ICurrentInsurer>().Context;
            if (insurer is null || insurer.AccountId != scope.AccountId || insurer.OrganizationId != scope.ActingOrganizationId)
            {
                return null;
            }
            receipts = receipts.IgnoreQueryFilters([TenantIsolation.FilterName]);
        }

        return await receipts
            .Where(x => x.OwnerTenantId == scope.OwnerTenantId
                && x.ActorAccountId == scope.AccountId
                && x.ActingOrganizationId == scope.ActingOrganizationId
                && x.OperationCode == scope.OperationCode
                && x.ContractVersion == scope.ContractVersion
                && x.ResourceScope == scope.ResourceScope
                && x.IdempotencyKey == scope.Key)
            .Select(x => new IdempotencyReceipt(x.Fingerprint, x.EffectKind, x.EffectId, x.EffectVersion))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> TryRecordReceiptAsync(
        DbTransaction transaction,
        IdempotencyScope scope,
        IdempotencyReceipt receipt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(receipt);
        if (scope.OwnerTenantId is null && (services.GetRequiredService<ICurrentInsurer>().Context is not { } insurer
            || insurer.AccountId != scope.AccountId || insurer.OrganizationId != scope.ActingOrganizationId))
        {
            throw new InvalidOperationException("An organization receipt requires the current insurer authority.");
        }
        await using OperationsDbContext database = await JoinAsync(transaction, cancellationToken);
        database.Add(new TechnicalReceipt
        {
            ReceiptId = Guid.NewGuid(),
            OperationCode = scope.OperationCode,
            ContractVersion = scope.ContractVersion,
            ActorAccountId = scope.AccountId,
            OwnerTenantId = scope.OwnerTenantId,
            ActingOrganizationId = scope.ActingOrganizationId,
            ResourceScope = scope.ResourceScope,
            IdempotencyKey = scope.Key,
            Fingerprint = receipt.Fingerprint,
            EffectKind = receipt.EffectKind,
            EffectId = receipt.EffectId,
            EffectVersion = receipt.EffectVersion,
            RecordedAt = clock.GetUtcNow(),
        });

        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException failure) when (
            failure.InnerException is SqlException { Number: 2601 or 2627 } sql
            && sql.Message.Contains(UniqueKey, StringComparison.Ordinal))
        {
            return false;
        }
    }

    public async Task EnqueueAsync(
        DbTransaction transaction, OutboxMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await using OperationsDbContext database = await JoinAsync(transaction, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        database.Add(new OutboxEvent
        {
            EventId = Guid.NewGuid(),
            OwnerTenantId = message.OwnerTenantId,
            SourceKind = message.SourceKind,
            SourceId = message.SourceId,
            StreamVersion = message.StreamVersion,
            EventType = message.EventType,
            DeliveryIntentCode = InternalDelivery,
            DispatchState = Pending,
            NextEligibleAt = now,
            CreatedAt = now,
        });
        await database.SaveChangesAsync(cancellationToken);
    }

    private static async Task<OperationsDbContext> JoinAsync(
        DbTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The transaction of the effect has already ended.");
        OperationsDbContext database = OperationsDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        return database;
    }
}
