using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private static async Task<bool> CurrentShareAsync(HttpContext http, TenantContext actor, RecipientAllocation allocation,
        System.Data.Common.DbTransaction transaction, CancellationToken token) =>
        http.RequestServices.GetService<ICurrentRecipientEvidence>() is { } verifier
        && await verifier.VerifyAsync(actor, allocation.CaseId, allocation.RequestId, allocation.DecisionVersion,
            new(allocation.PartyId, allocation.AmountRials, allocation.EvidenceId, allocation.EvidenceVersionId), transaction, token);

    private static async Task<IResult> RecordVerifiedPaymentAsync(Guid caseId, Guid requestId, VerifiedExternalPaymentInput body,
        HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IOrganizationRelationshipAuthority relationships,
        ICaseDocumentVersions documents, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock, CancellationToken token)
    {
        if (!TryParseRials(body.AmountRials, out decimal amount) || amount <= 0 || body.PaymentDate is not { } date
            || date == DateOnly.MinValue || body.ReceiptDocumentId == Guid.Empty || body.ReceiptVersionId == Guid.Empty)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["payment"] = ["A positive integer amount in rials, date and exact receipt version are required."],
            });
        }
        if (IdempotencyKeyProblem(http, out string key) is { } invalid)
        {
            return invalid;
        }

        TenantContext actor = Tenant(tenant);
        string operation = TenantOperations.RecordVerifiedExternalPayment.Code;
        IdempotencyScope submission = new(operation, InitialVersion, actor, $"{caseId:N}/{requestId:N}", key);
        byte[] digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(body with { AmountRials = ClaimFinancialSummary.Rials(amount) }));
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, token);
        var claim = await database.Requests.SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, token);
        if (parent is null || claim is null)
        {
            return Unavailable();
        }
        if (await ledger.FindReceiptAsync(submission, token) is { } previous)
        {
            if (!CryptographicOperations.FixedTimeEquals(previous.Fingerprint, digest))
            {
                return Conflict("idempotency_conflict");
            }
            var original = await database.PaymentVersions.AsNoTracking().SingleOrDefaultAsync(x => x.CaseId == caseId
                && x.RequestId == requestId && x.PaymentId == previous.EffectId && x.VersionNumber == InitialVersion, token);
            if (original is null)
            {
                return Unavailable();
            }
            http.Response.Headers["Idempotency-Replayed"] = "true";
            return RecordedPayment(http, original);
        }
        if (Precondition(http, claim) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open" || claim.State != "Accepted")
        {
            return Conflict("accepted_claim_required");
        }

        var version = await CurrentVersionAsync(database, caseId, requestId, token);
        var approved = await database.AmountDecisions.Where(x => x.CaseId == caseId && x.RequestId == requestId)
            .OrderByDescending(x => x.VersionNumber).FirstOrDefaultAsync(token);
        if (version.ClaimKind != "Financial" || parent.LossKind is not ("Financial" or "Both") || version.RecipientPartyId is not { } originalRecipient
            || approved is not { ReferralId: { } referralId, ResponseSequence: 2, EvidenceVersionId: not null }
            || approved.ClaimVersionNumber != version.VersionNumber
            || !await cases.AreAllPartiesAsync(caseId, [originalRecipient], token))
        {
            return Conflict("approved_payment_basis_required");
        }
        var referral = await database.Referrals.SingleOrDefaultAsync(x => x.ReferralId == referralId && x.CaseId == caseId
            && x.RequestId == requestId && x.ClaimVersionNumber == version.VersionNumber, token);
        if (referral is null || await relationships.LockActiveAsync(actor.TenantId, referral.InsurerOrganizationId, shared, token)
            is not { } active || active.RelationshipId != referral.RelationshipId || active.ProposalVersionId != referral.RelationshipProposalVersionId)
        {
            return Conflict("insurer_relationship_unavailable");
        }

        if (http.RequestServices.GetService<IFreshMfaEvidence>() is not { } mfa
            || !await mfa.IsValidAsync(http, operation, token))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }
        var shares = await database.Allocations.Where(x => x.CaseId == caseId && x.RequestId == requestId
            && x.DecisionVersion == approved.VersionNumber).ToArrayAsync(token);
        var allocation = shares.SingleOrDefault(x => x.PartyId == body.RecipientPartyId);
        if (shares.Length == 0 ? body.RecipientPartyId != null && body.RecipientPartyId != originalRecipient
            : allocation == null || shares.Sum(x => x.AmountRials) != approved.AmountRials
                || !await cases.AreAllPartiesAsync(caseId, [allocation.PartyId], token)
                || !await CurrentShareAsync(http, actor, allocation, shared, token))
            return Conflict("approved_payment_basis_required");
        var recipient = allocation?.PartyId ?? originalRecipient;
        ExternalPaymentEvidenceScope evidenceScope = new(caseId, requestId, version.VersionNumber, approved.VersionNumber,
            referral.InsurerOrganizationId, recipient, amount, date, body.ReceiptDocumentId, body.ReceiptVersionId);
        if (http.RequestServices.GetService<IVerifiedExternalPaymentEvidence>() is not { } evidence
            || !await documents.IsAvailableAsync(caseId, body.ReceiptDocumentId, body.ReceiptVersionId, token)
            || await evidence.VerifyAsync(actor, evidenceScope, shared, token) is not { Length: 32 } stableKey)
        {
            return Conflict("verified_payment_evidence_unavailable");
        }

        string reference = Convert.ToHexString(stableKey);
        bool referenceAlreadyRecorded = await database.Payments.FromSql($"""
            SELECT * FROM dbo.Clm_ClaimPayment WITH (UPDLOCK, HOLDLOCK)
            WHERE PayerOrganizationId = {referral.InsurerOrganizationId} AND VerifiedExternalReferenceKey = {reference}
            """).IgnoreQueryFilters([TenantIsolation.FilterName]).AnyAsync(token);
        bool exceedsApproval = await CurrentPaymentVersions(database, caseId, requestId)
            .Where(x => x.State == "Valid").SumAsync(x => x.AmountRials, token) > approved.AmountRials - amount;
        bool exceedsShare = allocation != null && await CurrentPaymentVersions(database, caseId, requestId)
            .Where(x => x.State == "Valid" && x.RecipientPartyId == recipient)
            .SumAsync(x => x.AmountRials, token) > allocation.AmountRials - amount;
        bool held = referenceAlreadyRecorded || exceedsApproval || exceedsShare;
        Guid paymentId = Guid.NewGuid();
        DateTimeOffset now = clock.GetUtcNow();
        ClaimPaymentVersion recorded = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId, VersionNumber = InitialVersion,
            AmountDecisionVersionNumber = approved.VersionNumber, RecipientPartyId = recipient, ReceiptDocumentId = body.ReceiptDocumentId,
            ReceiptVersionId = body.ReceiptVersionId, AmountRials = amount, PaymentDate = date, State = held ? "Discrepancy" : "Valid",
            RecordedByAccountId = actor.AccountId, RecordedAt = now,
        };
        database.AddRange(new ClaimPayment
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId,
            PayerOrganizationId = referral.InsurerOrganizationId, RecordingOrganizationId = actor.OrganizationId,
            // A verified identity is reserved once even when its financial application is held for review.
            VerifiedExternalReferenceKey = referenceAlreadyRecorded ? null : reference,
        }, recorded);
        if (held)
        {
            database.PaymentDiscrepancies.Add(new ClaimPaymentDiscrepancy
            {
                OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = requestId, PaymentId = paymentId,
                DiscrepancyId = Guid.NewGuid(), PaymentVersionNumber = InitialVersion, Reason = "Verified payment requires discrepancy review.",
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

        await RecordAsync(shared, claim, actor, operation, held ? "ExternalPaymentHeld" : "ExternalPaymentRecorded",
            audit, ledger, token);
        if (!await ledger.TryRecordReceiptAsync(shared, submission, new IdempotencyReceipt(digest, "ClaimPayment", paymentId, "1"), token))
        {
            return Conflict("operation_in_progress");
        }
        await transaction.CommitAsync(token);
        SetETag(http, VersionOf(claim));
        return RecordedPayment(http, recorded);
    }

    private static IResult RecordedPayment(HttpContext http, ClaimPaymentVersion payment)
    {
        http.Response.Headers.CacheControl = "no-store";
        return Results.Json(new PaymentSummary(payment.PaymentId, payment.VersionNumber, payment.State, payment.PaymentDate,
            ClaimFinancialSummary.Rials(payment.AmountRials)), statusCode: StatusCodes.Status201Created);
    }
}

internal sealed record VerifiedExternalPaymentInput(string? AmountRials, DateOnly? PaymentDate, Guid ReceiptDocumentId, Guid ReceiptVersionId,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Guid? RecipientPartyId = null);
