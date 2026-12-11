using System.Data.Common;
using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Aud.Writing;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Makes one step of a transaction fail after the product's own code has really written its row, so
/// that a test can see whether the row, and everything before it, is rolled back.
/// </summary>
internal sealed class Faults
{
    internal const string Message = "synthetic-injected-failure-51d7";

    internal bool AfterAudit { get; set; }

    internal bool AfterOutbox { get; set; }

    internal void Register(IServiceCollection services)
    {
        services.AddScoped<IAuditTrail>(provider =>
            new Audit(ActivatorUtilities.CreateInstance<AuditTrail>(provider), this));
        services.AddScoped<IOperationLedger>(provider =>
            new Ledger(ActivatorUtilities.CreateInstance<OperationLedger>(provider), this));
    }

    private static void ThrowIf(bool fail)
    {
        if (fail)
        {
            throw new InvalidOperationException(Message);
        }
    }

    private sealed class Audit(IAuditTrail inner, Faults faults) : IAuditTrail
    {
        public async Task AppendAsync(
            DbTransaction transaction, AuditEffect effect, CancellationToken cancellationToken)
        {
            await inner.AppendAsync(transaction, effect, cancellationToken);
            ThrowIf(faults.AfterAudit);
        }

        public Task RecordRefusalAsync(AuditRefusal refusal, CancellationToken cancellationToken) =>
            inner.RecordRefusalAsync(refusal, cancellationToken);
    }

    private sealed class Ledger(IOperationLedger inner, Faults faults) : IOperationLedger
    {
        public Task<IdempotencyReceipt?> FindReceiptAsync(
            IdempotencyScope scope, CancellationToken cancellationToken) =>
            inner.FindReceiptAsync(scope, cancellationToken);

        public Task<bool> TryRecordReceiptAsync(
            DbTransaction transaction,
            IdempotencyScope scope,
            IdempotencyReceipt receipt,
            CancellationToken cancellationToken) =>
            inner.TryRecordReceiptAsync(transaction, scope, receipt, cancellationToken);

        public async Task EnqueueAsync(
            DbTransaction transaction, OutboxMessage message, CancellationToken cancellationToken)
        {
            await inner.EnqueueAsync(transaction, message, cancellationToken);
            ThrowIf(faults.AfterOutbox);
        }
    }
}
