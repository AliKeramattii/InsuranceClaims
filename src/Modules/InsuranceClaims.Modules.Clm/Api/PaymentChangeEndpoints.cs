using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Contracts;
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
    private static Task<IResult> CorrectPaymentAsync(Guid caseId, Guid requestId, Guid paymentId, PaymentCorrectionInput body,
        HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, ICaseDocumentVersions documents,
        IAuditTrail audit, IOperationLedger ledger, TimeProvider clock, CancellationToken token)
    {
        if (!TryParseRials(body.AmountRials, out decimal amount) || amount <= 0 || body.PaymentDate is not { } date
            || date == DateOnly.MinValue)
        {
            return Task.FromResult<IResult>(ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["payment"] = ["A positive integer amount in rials and payment date are required."],
            }));
        }
        return ChangePaymentAsync(caseId, requestId, paymentId,
            new(body.PaymentVersionNumber, body.Reason, body.EvidenceDocumentId, body.EvidenceVersionId, amount, date),
            TenantOperations.CorrectExternalPayments, http, database, cases, tenant, documents, audit, ledger, clock, token);
    }

    private static Task<IResult> VoidPaymentAsync(Guid caseId, Guid requestId, Guid paymentId, PaymentVoidInput body,
        HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, ICaseDocumentVersions documents,
        IAuditTrail audit, IOperationLedger ledger, TimeProvider clock, CancellationToken token) =>
        ChangePaymentAsync(caseId, requestId, paymentId,
            new(body.PaymentVersionNumber, body.Reason, body.EvidenceDocumentId, body.EvidenceVersionId, null, null),
            TenantOperations.VoidExternalPayments, http, database, cases, tenant, documents, audit, ledger, clock, token);

    private static async Task<IResult> ChangePaymentAsync(Guid caseId, Guid requestId, Guid paymentId, PaymentChange change,
        TenantOperation operation, HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant,
        ICaseDocumentVersions documents, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock, CancellationToken token)
    {
        string? reason = change.Reason?.Trim();
        if (reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl) || change.PaymentVersionNumber < 1
            || change.EvidenceDocumentId == Guid.Empty || change.EvidenceVersionId == Guid.Empty)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["paymentChange"] = ["The exact current payment version, a reason and evidence document version are required."],
            });
        }
        if (IdempotencyKeyProblem(http, out string key) is { } invalid)
        {
            return invalid;
        }

        TenantContext actor = Tenant(tenant);
        IdempotencyScope submission = new(operation.Code, InitialVersion, actor, $"{caseId:N}/{requestId:N}/{paymentId:N}", key);
        byte[] digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(change with { Reason = reason }));
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, token);
        var claim = await database.Requests.SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, token);
        var payment = await database.Payments.SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId
            && x.PaymentId == paymentId, token);
        if (parent is null || claim is null || payment is null)
        {
            return Unavailable();
        }
        if (payment.RecordingOrganizationId != actor.OrganizationId)
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "payment_recording_organization_required");
        }
        if (await ledger.FindReceiptAsync(submission, token) is { } previous)
        {
            if (!CryptographicOperations.FixedTimeEquals(previous.Fingerprint, digest))
            {
                return Conflict("idempotency_conflict");
            }
            var original = await database.PaymentVersions.AsNoTracking().SingleOrDefaultAsync(x => x.CaseId == caseId
                && x.RequestId == requestId && x.PaymentId == previous.EffectId && x.VersionNumber == change.PaymentVersionNumber + 1, token);
            if (original is null)
            {
                return Unavailable();
            }
            http.Response.Headers["Idempotency-Replayed"] = "true";
            return PaymentChangeResult(http, original);
        }
        if (Precondition(http, claim) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open")
        {
            return Conflict("case_not_open");
        }

        var current = await CurrentPaymentVersions(database, caseId, requestId).SingleOrDefaultAsync(x => x.PaymentId == paymentId, token);
        if (current is null)
        {
            return Unavailable();
        }
        if (current.VersionNumber != change.PaymentVersionNumber)
        {
            return Conflict("payment_version_changed");
        }
        if (current.State != "Valid" || await database.OpenDiscrepancies(caseId)
            .AnyAsync(x => x.RequestId == requestId && x.PaymentId == paymentId, token))
        {
            return Conflict("payment_change_blocked");
        }

        bool voided = change.AmountRials is null;
        decimal amount = change.AmountRials ?? current.AmountRials;
        DateOnly date = change.PaymentDate ?? current.PaymentDate;
        if (!voided)
        {
            if (current.AmountRials == amount && current.PaymentDate == date)
            {
                return Conflict("payment_unchanged");
            }
            decimal? approved = await database.AmountDecisions.Where(x => x.CaseId == caseId && x.RequestId == requestId)
                .OrderByDescending(x => x.VersionNumber)
                .Select(x => x.VersionNumber == current.AmountDecisionVersionNumber ? (decimal?)x.AmountRials : null)
                .FirstOrDefaultAsync(token);
            var shares = await database.Allocations.Where(x => x.CaseId == caseId && x.RequestId == requestId
                && x.DecisionVersion == current.AmountDecisionVersionNumber).ToArrayAsync(token);
            if (shares.Length > 0)
            {
                var allocation = shares.SingleOrDefault(x => x.PartyId == current.RecipientPartyId);
                if (allocation == null || shares.Sum(x => x.AmountRials) != approved
                    || !await cases.AreAllPartiesAsync(caseId, [allocation.PartyId], token)
                    || !await CurrentShareAsync(http, actor, allocation, shared, token)
                    || await CurrentPaymentVersions(database, caseId, requestId)
                        .Where(x => x.PaymentId != paymentId && x.State == "Valid" && x.RecipientPartyId == allocation.PartyId)
                        .SumAsync(x => x.AmountRials, token) > allocation.AmountRials - amount)
                    return Conflict("payment_correction_requires_discrepancy_review");
            }
            if (approved is null || await CurrentPaymentVersions(database, caseId, requestId)
                .Where(x => x.PaymentId != paymentId && x.State == "Valid").SumAsync(x => x.AmountRials, token) > approved.Value - amount)
            {
                return Conflict("payment_correction_requires_discrepancy_review");
            }
        }

        if (http.RequestServices.GetService<IFreshMfaEvidence>() is not { } mfa
            || !await mfa.IsValidAsync(http, operation.Code, token))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }
        PaymentChangeEvidenceScope scope = new(caseId, requestId, paymentId, current.VersionNumber, operation.Code,
            current.AmountRials, current.PaymentDate, amount, date, change.EvidenceDocumentId, change.EvidenceVersionId);
        if (http.RequestServices.GetService<IPaymentChangeEvidence>() is not { } evidence
            || !await documents.IsAvailableAsync(caseId, change.EvidenceDocumentId, change.EvidenceVersionId, token)
            || !await evidence.IsVerifiedAsync(actor, scope, shared, token))
        {
            return Conflict("payment_change_evidence_unavailable");
        }

        DateTimeOffset now = clock.GetUtcNow();
        ClaimPaymentVersion recorded = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId,
            VersionNumber = current.VersionNumber + 1, AmountDecisionVersionNumber = current.AmountDecisionVersionNumber,
            RecipientPartyId = current.RecipientPartyId, ReceiptDocumentId = current.ReceiptDocumentId,
            ReceiptVersionId = current.ReceiptVersionId, ChangeEvidenceDocumentId = change.EvidenceDocumentId,
            ChangeEvidenceVersionId = change.EvidenceVersionId, AmountRials = amount, PaymentDate = date,
            State = voided ? "Voided" : "Valid", Reason = reason, RecordedByAccountId = actor.AccountId, RecordedAt = now,
        };
        database.PaymentVersions.Add(recorded);
        if (voided || amount != current.AmountRials)
        {
            database.PaymentDiscrepancies.Add(new ClaimPaymentDiscrepancy
            {
                OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId,
                DiscrepancyId = Guid.NewGuid(), PaymentVersionNumber = recorded.VersionNumber, Reason = "Payment change affected the balance.",
                ReportedAt = now, ReportedByAccountId = actor.AccountId, ReportingOrganizationId = actor.OrganizationId,
            });
        }

        claim.UpdatedAt = now;
        database.Entry(claim).Property(x => x.UpdatedAt).IsModified = true;
        try
        {
            await database.SaveChangesAsync(token);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }

        await RecordAsync(shared, claim, actor, operation.Code, voided ? "ExternalPaymentVoided" : "ExternalPaymentCorrected", audit, ledger, token);
        if (!await ledger.TryRecordReceiptAsync(shared, submission,
            new IdempotencyReceipt(digest, "ClaimPayment", paymentId, recorded.VersionNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)), token))
        {
            return Conflict("operation_in_progress");
        }
        await transaction.CommitAsync(token);
        SetETag(http, VersionOf(claim));
        return PaymentChangeResult(http, recorded);
    }

    private static IResult PaymentChangeResult(HttpContext http, ClaimPaymentVersion payment)
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new PaymentSummary(payment.PaymentId, payment.VersionNumber, payment.State, payment.PaymentDate,
            ClaimFinancialSummary.Rials(payment.AmountRials)));
    }

    private sealed record PaymentChange(int PaymentVersionNumber, string? Reason, Guid EvidenceDocumentId, Guid EvidenceVersionId,
        decimal? AmountRials, DateOnly? PaymentDate);
}

internal sealed record PaymentCorrectionInput(int PaymentVersionNumber, string? Reason, Guid EvidenceDocumentId,
    Guid EvidenceVersionId, string? AmountRials, DateOnly? PaymentDate);
internal sealed record PaymentVoidInput(int PaymentVersionNumber, string? Reason, Guid EvidenceDocumentId, Guid EvidenceVersionId);
