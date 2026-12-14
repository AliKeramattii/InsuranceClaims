using System.Security.Cryptography;
using System.Text;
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
    private static async Task<IResult> CreateReplacementAsync(Guid caseId, Guid requestId, ClaimReplacementInput body,
        HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IAuditTrail audit,
        IOperationLedger ledger, TimeProvider clock, CancellationToken token)
    {
        string? reason = body.Reason?.Trim();
        if (reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["reason"] = ["Required, maximum 500 characters."] });
        }
        if (IdempotencyKeyProblem(http, out string key) is { } invalid)
        {
            return invalid;
        }

        TenantContext actor = Tenant(tenant);
        string action = TenantOperations.CreateClaimReplacements.Code;
        IdempotencyScope submission = new(action, InitialVersion, actor, $"{caseId:N}/{requestId:N}", key);
        byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(reason));
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        var shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, token);
        var original = await database.Requests.AsNoTracking().SingleOrDefaultAsync(
            x => x.CaseId == caseId && x.RequestId == requestId, token);
        if (parent is null || original is null)
        {
            return Unavailable();
        }

        if (await ledger.FindReceiptAsync(submission, token) is { } previous)
        {
            if (!CryptographicOperations.FixedTimeEquals(previous.Fingerprint, digest))
            {
                return Conflict("idempotency_conflict");
            }
            var replay = await database.Requests.AsNoTracking().SingleOrDefaultAsync(x => x.CaseId == caseId
                && x.RequestId == previous.EffectId && x.ReplacesRequestId == requestId, token);
            if (replay is null)
            {
                return Unavailable();
            }
            http.Response.Headers["Idempotency-Replayed"] = "true";
            return Created(http, ReplacementCreated(replay), previous.EffectVersion);
        }

        if (Precondition(http, original) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open")
        {
            return Conflict("case_not_open");
        }
        if (!await database.Referrals.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId, token))
        {
            return Conflict("replacement_requires_referral");
        }

        DateTimeOffset now = clock.GetUtcNow();
        ClaimRequest replacement = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = Guid.NewGuid(), CreatedAt = now, UpdatedAt = now,
            ReplacesRequestId = requestId, ReplacementReason = reason,
        };
        database.AddRange(replacement, new ClaimVersion
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = replacement.RequestId, VersionNumber = InitialVersion,
        });
        await database.SaveChangesAsync(token);
        string tag = VersionOf(replacement);
        await RecordAsync(shared, replacement, actor, action, "ClaimReplacementCreated", audit, ledger, token);
        if (!await ledger.TryRecordReceiptAsync(shared, submission, new IdempotencyReceipt(digest, ResourceKind, replacement.RequestId, tag), token))
        {
            return Conflict("operation_in_progress");
        }
        await transaction.CommitAsync(token);
        return Created(http, ReplacementCreated(replacement), tag);
    }

    private static ClaimDraftDetail ReplacementCreated(ClaimRequest replacement) =>
        new(replacement.CaseId, replacement.RequestId, Draft, replacement.CreatedAt, replacement.CreatedAt,
            InitialVersion, null, null, null, null, ReplacesRequestId: replacement.ReplacesRequestId,
            ReplacementReason: replacement.ReplacementReason);

    private static async Task<string?> ReplacementBlockerAsync(ClmDbContext database, ClaimRequest replacement,
        Guid? insurerOrganizationId, CancellationToken token)
    {
        if (replacement.ReplacesRequestId is not { } originalId)
        {
            return null;
        }
        Guid caseId = replacement.CaseId;
        Guid? previousInsurer = await database.Referrals.Where(x => x.CaseId == caseId && x.RequestId == originalId)
            .OrderByDescending(x => x.ClaimVersionNumber).Select(x => (Guid?)x.InsurerOrganizationId).FirstOrDefaultAsync(token);
        if (previousInsurer is null)
        {
            return "replacement_original_disposition_pending";
        }
        if (insurerOrganizationId is { } insurer && previousInsurer == insurer)
        {
            return "replacement_destination_unchanged";
        }
        if (await database.PaymentVersions.AnyAsync(x => x.CaseId == caseId && x.RequestId == originalId && x.State == "Valid", token))
        {
            return "replacement_paid_original_review_required";
        }

        int? originalVersion = await database.Versions.Where(x => x.CaseId == caseId && x.RequestId == originalId)
            .MaxAsync(x => (int?)x.VersionNumber, token);
        if (originalVersion is null || !await database.Dispositions.AnyAsync(x => x.CaseId == caseId && x.RequestId == originalId
                && x.ClaimVersionNumber == originalVersion, token)
            || await database.OpenDiscrepancies(caseId).AnyAsync(x => x.RequestId == originalId, token)
            || await database.OpenObjections(caseId).AnyAsync(objection => database.Referrals.Any(x =>
                x.CaseId == caseId && x.RequestId == originalId && x.ReferralId == objection.ReferralId), token))
        {
            return "replacement_original_disposition_pending";
        }
        return null;
    }
}

internal sealed record ClaimReplacementInput(string? Reason);
