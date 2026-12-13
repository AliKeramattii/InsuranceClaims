using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private static async Task<IResult> ReportExternalPaymentAsync(Guid caseId, Guid requestId, ExternalPaymentInput body,
        HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant,
        ICaseDocumentVersions documents, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        string? reason = body.Reason?.Trim();
        if (!TryParseRials(body.AmountRials, out decimal amount) || amount <= 0 || body.PaymentDate is not { } date
            || date == DateOnly.MinValue || body.PayerOrganizationId == Guid.Empty
            || body.ReceiptDocumentId == Guid.Empty || body.ReceiptVersionId == Guid.Empty
            || reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["payment"] = ["A positive integer amount in rials, date, payer, exact receipt version and reason are required."],
            });
        }
        if (IdempotencyKeyProblem(http, out string key) is { } invalid)
        {
            return invalid;
        }

        TenantContext actor = Tenant(tenant);
        string operation = TenantOperations.ReportUnverifiedExternalPayments.Code;
        IdempotencyScope scope = new(operation, InitialVersion, actor, $"{caseId:N}/{requestId:N}", key);
        byte[] digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            body with { AmountRials = ClaimFinancialSummary.Rials(amount), Reason = reason }));
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
        ClaimRequest? claim = await database.Requests.SingleOrDefaultAsync(
            x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        if (parent is null || claim is null)
        {
            return Unavailable();
        }

        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } previous)
        {
            if (!CryptographicOperations.FixedTimeEquals(previous.Fingerprint, digest))
            {
                return Conflict("idempotency_conflict");
            }
            ClaimPaymentDiscrepancy? existing = await database.PaymentDiscrepancies.SingleOrDefaultAsync(
                x => x.CaseId == caseId && x.RequestId == requestId && x.DiscrepancyId == previous.EffectId,
                cancellationToken);
            if (existing is null)
            {
                return Unavailable();
            }
            http.Response.Headers["Idempotency-Replayed"] = "true";
            return Reported(http, existing);
        }

        if (Precondition(http, claim) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open")
        {
            return Conflict("case_not_open");
        }
        Guid? payer = await database.Referrals.Where(x => x.CaseId == caseId && x.RequestId == requestId)
            .OrderByDescending(x => x.ClaimVersionNumber).Select(x => (Guid?)x.InsurerOrganizationId)
            .FirstOrDefaultAsync(cancellationToken);
        if (payer is null)
        {
            return Conflict("payment_referral_required");
        }
        if (body.PayerOrganizationId != payer.Value)
        {
            return Conflict("payment_payer_not_referral_destination");
        }
        if (!await documents.IsAvailableAsync(caseId, body.ReceiptDocumentId, body.ReceiptVersionId, cancellationToken))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["receiptVersionId"] = ["Use an available receipt version from this case."],
            });
        }
        if (http.RequestServices.GetService<IFreshMfaEvidence>() is not { } mfa
            || !await mfa.IsValidAsync(http, operation, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }

        DateTimeOffset now = clock.GetUtcNow();
        Guid paymentId = Guid.NewGuid();
        ClaimPaymentDiscrepancy discrepancy = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId,
            DiscrepancyId = Guid.NewGuid(), PaymentVersionNumber = 1, Reason = reason, ReportedAt = now,
            ReportedByAccountId = actor.AccountId, ReportingOrganizationId = actor.OrganizationId,
        };
        database.AddRange(new ClaimPayment
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId,
            PayerOrganizationId = payer.Value, RecordingOrganizationId = actor.OrganizationId,
        }, new ClaimPaymentVersion
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId,
            VersionNumber = 1, AmountRials = amount, PaymentDate = date, State = "Discrepancy", Reason = reason,
            ReceiptDocumentId = body.ReceiptDocumentId, ReceiptVersionId = body.ReceiptVersionId,
            RecordedByAccountId = actor.AccountId, RecordedAt = now,
        }, discrepancy);
        claim.UpdatedAt = now;
        database.Entry(claim).Property(x => x.UpdatedAt).IsModified = true;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }

        const string DiscrepancyKind = "PaymentDiscrepancy";
        await RecordAsync(shared, claim, actor, operation, "ExternalPaymentReported", audit, ledger, cancellationToken);
        if (!await ledger.TryRecordReceiptAsync(shared, scope,
            new IdempotencyReceipt(digest, DiscrepancyKind, discrepancy.DiscrepancyId, "1"), cancellationToken))
        {
            return Conflict("operation_in_progress");
        }
        await transaction.CommitAsync(cancellationToken);
        SetETag(http, VersionOf(claim));
        return Reported(http, discrepancy);
    }

    internal static bool TryParseRials(string? input, out decimal amount)
    {
        amount = 0;
        return input is { Length: > 0 and <= 19 } && input.All(char.IsAsciiDigit)
            && decimal.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out amount);
    }
}

internal sealed record ExternalPaymentInput(string? AmountRials, DateOnly? PaymentDate, Guid PayerOrganizationId,
    Guid ReceiptDocumentId, Guid ReceiptVersionId, string? Reason);
