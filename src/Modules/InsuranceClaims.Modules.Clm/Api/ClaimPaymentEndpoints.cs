using System.Security.Cryptography;
using System.Text.Json;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private static async Task<IResult> GetPaymentHistoryAsync(Guid caseId, Guid requestId, Guid paymentId,
        int? beforeVersion, HttpContext http, ClmDbContext database, ICurrentTenant tenant, IDisclosureAudit audit,
        CancellationToken cancellationToken)
    {
        if (beforeVersion is <= 0)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["beforeVersion"] = ["Must be greater than zero."],
            });
        }

        var payment = await database.Payments.AsNoTracking().Where(x => x.CaseId == caseId && x.RequestId == requestId
            && x.PaymentId == paymentId).Select(x => new { x.PayerOrganizationId, x.RecordingOrganizationId })
            .SingleOrDefaultAsync(cancellationToken);
        if (payment is null)
        {
            return Unavailable();
        }

        var page = await database.PaymentVersions.AsNoTracking().Where(x => x.CaseId == caseId
                && x.RequestId == requestId && x.PaymentId == paymentId
                && (beforeVersion == null || x.VersionNumber < beforeVersion))
            .OrderByDescending(x => x.VersionNumber).Take(ListLimit + 1)
            .Select(x => new
            {
                x.VersionNumber, x.State, x.PaymentDate, x.AmountRials, x.RecordedAt, x.AmountDecisionVersionNumber,
                x.RecipientPartyId, x.ReceiptDocumentId, x.ReceiptVersionId, x.ChangeEvidenceDocumentId,
                x.ChangeEvidenceVersionId, x.RecordedByAccountId, x.Reason,
            })
            .ToListAsync(cancellationToken);

        await AuditFinancialReadAsync(audit, Tenant(tenant), requestId, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new
        {
            items = page.Take(ListLimit).Select(x => new
            {
                x.VersionNumber, x.State, x.PaymentDate, amountRials = ClaimFinancialSummary.Rials(x.AmountRials), x.RecordedAt,
                x.AmountDecisionVersionNumber, x.RecipientPartyId, x.ReceiptDocumentId, x.ReceiptVersionId, x.ChangeEvidenceDocumentId,
                x.ChangeEvidenceVersionId, x.RecordedByAccountId, x.Reason, payment.PayerOrganizationId, payment.RecordingOrganizationId,
            }),
            nextBeforeVersion = page.Count > ListLimit ? (int?)page[ListLimit - 1].VersionNumber : null,
        });
    }

    private static async Task<IResult> ListPaymentsAsync(Guid caseId, Guid requestId, int? offset, int? limit,
        HttpContext http, ClmDbContext database, ICurrentTenant tenant, IDisclosureAudit audit,
        CancellationToken cancellationToken)
    {
        int skip = offset ?? 0;
        int count = limit ?? ListLimit;
        if (skip < 0 || count is < 1 or > ListLimit || skip > int.MaxValue - count)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["pagination"] = ["Offset must be non-negative and limit must be between 1 and 100."],
            });
        }

        if (!await database.Requests.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken))
        {
            return Unavailable();
        }

        var page = await CurrentPaymentVersions(database, caseId, requestId)
            .OrderByDescending(x => x.PaymentDate).ThenBy(x => x.PaymentId).Skip(skip).Take(count + 1)
            .Select(x => new { x.PaymentId, x.VersionNumber, x.State, x.PaymentDate, x.AmountRials })
            .ToListAsync(cancellationToken);

        await AuditFinancialReadAsync(audit, Tenant(tenant), requestId, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new ClaimPaymentList(
            [.. page.Take(count).Select(x => new PaymentSummary(x.PaymentId, x.VersionNumber, x.State,
                x.PaymentDate, ClaimFinancialSummary.Rials(x.AmountRials)))],
            page.Count > count ? skip + count : null));
    }

    private static async Task<IResult> ReportPaymentDiscrepancyAsync(Guid caseId, Guid requestId, Guid paymentId,
        ReportPaymentDiscrepancyInput body, HttpContext http, ClmDbContext database, ICaseDirectory cases,
        ICurrentTenant tenant, IOperationLedger ledger, IAuditTrail audit, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = [];
        if (body.PaymentVersionNumber is not > 0)
        {
            errors["paymentVersionNumber"] = ["Must be greater than zero."];
        }
        string? reason = body.Reason?.Trim();
        if (reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl))
        {
            errors["reason"] = ["Required, maximum 500 characters, without control characters."];
        }
        if (errors.Count != 0)
        {
            return ApiProblem.InvalidFields(errors);
        }
        if (IdempotencyKeyProblem(http, out string key) is { } invalid)
        {
            return invalid;
        }

        TenantContext actor = Tenant(tenant);
        const string DiscrepancyKind = "PaymentDiscrepancy";
        string operation = TenantOperations.ReportPaymentDiscrepancies.Code;
        IdempotencyScope scope = new(operation, InitialVersion, actor, $"{caseId:N}/{requestId:N}/{paymentId:N}", key);
        byte[] digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new ReportPaymentDiscrepancyInput(body.PaymentVersionNumber, reason)));
        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
        if (parent is null)
        {
            return Unavailable();
        }

        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } receipt)
        {
            if (!CryptographicOperations.FixedTimeEquals(receipt.Fingerprint, digest))
            {
                return Conflict("idempotency_conflict");
            }

            ClaimPaymentDiscrepancy? existing = await database.PaymentDiscrepancies.AsNoTracking().SingleOrDefaultAsync(
                x => x.CaseId == caseId && x.RequestId == requestId && x.PaymentId == paymentId
                    && x.DiscrepancyId == receipt.EffectId, cancellationToken);
            if (existing is null)
            {
                return Unavailable();
            }
            http.Response.Headers["Idempotency-Replayed"] = "true";
            return Reported(http, existing);
        }

        if (parent.State != "Open")
        {
            return Conflict("case_not_open");
        }

        int? current = await CurrentPaymentVersions(database, caseId, requestId).Where(x => x.PaymentId == paymentId)
            .Select(x => (int?)x.VersionNumber).SingleOrDefaultAsync(cancellationToken);
        if (current is null)
        {
            return Unavailable();
        }
        if (current != body.PaymentVersionNumber)
        {
            return Conflict("payment_version_changed");
        }

        ClaimPaymentDiscrepancy discrepancy = new()
        {
            OwnerTenantId = actor.TenantId,
            CaseId = caseId,
            RequestId = requestId,
            PaymentId = paymentId,
            DiscrepancyId = Guid.NewGuid(),
            PaymentVersionNumber = current.Value,
            Reason = reason!,
            ReportedAt = clock.GetUtcNow(),
            ReportedByAccountId = actor.AccountId,
            ReportingOrganizationId = actor.OrganizationId,
        };
        database.PaymentDiscrepancies.Add(discrepancy);
        await database.SaveChangesAsync(cancellationToken);
        await audit.AppendAsync(shared, new AuditEffect(operation, actor.AccountId, actor.TenantId, actor.OrganizationId,
            DiscrepancyKind, discrepancy.DiscrepancyId), cancellationToken);
        await ledger.EnqueueAsync(shared, new OutboxMessage(actor.TenantId, DiscrepancyKind, discrepancy.DiscrepancyId,
            1, "PaymentDiscrepancyReported"), cancellationToken);
        if (!await ledger.TryRecordReceiptAsync(shared, scope,
            new IdempotencyReceipt(digest, DiscrepancyKind, discrepancy.DiscrepancyId, "1"), cancellationToken))
        {
            return Conflict("operation_in_progress");
        }

        await transaction.CommitAsync(cancellationToken);
        return Reported(http, discrepancy);
    }

    private static IResult Reported(HttpContext http, ClaimPaymentDiscrepancy report)
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            report.DiscrepancyId, report.PaymentId, report.PaymentVersionNumber, report.State, report.ReportedAt,
        }, statusCode: StatusCodes.Status201Created);
    }
}

internal sealed record ReportPaymentDiscrepancyInput(int? PaymentVersionNumber, string? Reason);
internal sealed record PaymentSummary(Guid PaymentId, int VersionNumber, string State, DateOnly PaymentDate, string AmountRials);
internal sealed record ClaimPaymentList(IReadOnlyList<PaymentSummary> Items, int? NextOffset);
