using System.Security.Cryptography;
using System.Text.Json;
using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Asm.Api;

internal static partial class AssessmentEndpoints
{
    private sealed record BodilyCommand(Guid EvidenceId, Guid EvidenceVersionId, Guid? TargetAssessorId = null);
    private sealed record BodilyView(string State, int ReportVersion, Guid? RoundId, DateTimeOffset? ExpiresAt);

    private static void MapBodily(RouteGroupBuilder cases)
    {
        var group = cases.MapGroup("bodily-assessment");
        foreach (var (audience, permission) in new[]
        {
            ("Broker", TenantOperations.ReadAssessment), ("Offer", TenantOperations.RespondToAssessmentOffers),
            ("Assignment", TenantOperations.WorkOnAssignments),
        })
        {
            group.MapGet(audience, (Guid caseId, HttpContext http, CancellationToken token) =>
                    ReadBodilyAsync(caseId, audience, http, token))
                .RequirePermission(permission).WithName("GetBodily" + audience);
        }
        foreach (var (action, permission) in new[]
        {
            ("Offer", TenantOperations.ManageAssessmentOffers), ("Reassess", TenantOperations.OfferReassessment),
            ("Withdraw", TenantOperations.ManageAssessmentOffers), ("Accept", TenantOperations.RespondToAssessmentOffers),
            ("Decline", TenantOperations.RespondToAssessmentOffers), ("Assign", TenantOperations.AssignReassessment),
            ("Terminate", TenantOperations.ResolveAssessmentRounds),
            ("Revoke", TenantOperations.RevokeAssignments), ("Start", TenantOperations.WorkOnAssignments),
            ("RequestDocuments", TenantOperations.WorkOnAssignments), ("Resume", TenantOperations.WorkOnAssignments),
            ("Submit", TenantOperations.WorkOnAssignments), ("Correct", TenantOperations.ReviewReports),
            ("Approve", TenantOperations.ReviewReports),
        })
        {
            group.MapPost(action, (Guid caseId, BodilyCommand body, HttpContext http, CancellationToken token) =>
                    WriteBodilyAsync(caseId, action, body, http, token))
                .RequirePermission(permission).WithName("Bodily" + action);
        }
    }

    internal static string? NextBodilyState(BodilyEvent? last, string action, Guid accountId, DateTimeOffset now,
        bool previouslyApproved = false)
    {
        bool own = last?.AssessorId == accountId;
        return (last?.State, action) switch
        {
            (null or "Revoked" or "Terminated", "Offer") when !previouslyApproved => "Offered",
            ("Revoked" or "Terminated" or "Approved", "Assign") when previouslyApproved => "Assigned",
            ("Revoked" or "Terminated", "Reassess") when previouslyApproved => "Offered",
            ("Approved", "Reassess") => "Offered",
            ("Offered", "Withdraw") => "Revoked",
            ("Offered", "Decline") when last!.RecordedAt <= now && now < last.RecordedAt + AcceptanceWindow => "Declined",
            ("Offered" or "Assigned" or "InProgress" or "AwaitingDocuments" or "CorrectionRequested"
                or "Submitted" or "Revoked", "Terminate") when !own => "Terminated",
            ("Offered", "Accept") when last!.RecordedAt <= now && now < last.RecordedAt + AcceptanceWindow => "Assigned",
            ("Assigned" or "InProgress" or "AwaitingDocuments", "Revoke") when !own => "Revoked",
            ("Assigned", "Start") when own => "InProgress",
            ("InProgress", "RequestDocuments") when own => "AwaitingDocuments",
            ("AwaitingDocuments", "Resume") when own => "InProgress",
            ("InProgress" or "CorrectionRequested", "Submit") when own => "Submitted",
            ("Submitted", "Correct") when !own => "CorrectionRequested",
            ("Submitted", "Approve") when !own => "Approved",
            _ => null,
        };
    }

    private static IResult BodilyResult(HttpContext http, BodilyEvent? row, DateTimeOffset now, bool previouslyApproved)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (row == null) http.Response.Headers.ETag = "\"0\"";
        else SetETag(http, row.RowVersion);
        DateTimeOffset? expiry = row?.State == "Offered" ? row.RecordedAt + AcceptanceWindow : null;
        var stage = row?.State == "Terminated" && previouslyApproved ? "ReassessmentClosed"
            : row?.State == "Revoked" && previouslyApproved ? "ReassessmentRequired"
            : expiry <= now ? "Expired" : row?.State ?? "Pending";
        return Results.Ok(new BodilyView(stage,
            row?.ReportVersion ?? 0, row?.RoundId, expiry));
    }

    private static Task<BodilyEvent?> LatestBodilyAsync(AsmDbContext db, Guid caseId, CancellationToken token) =>
        db.BodilyEvents.AsNoTracking().Where(x => x.CaseId == caseId && x.Action != "Decline").OrderByDescending(x => x.Sequence).FirstOrDefaultAsync(token);

    private static Task<bool> DeclinedAsync(AsmDbContext db, BodilyEvent offer, Guid account, CancellationToken token) =>
        db.BodilyEvents.AnyAsync(x => x.CaseId == offer.CaseId && x.RoundId == offer.RoundId &&
            x.Sequence > offer.Sequence && x.Action == "Decline" && x.ActorId == account, token);

    private static Task<bool> HadApprovalAsync(AsmDbContext db, Guid caseId, CancellationToken token) =>
        db.BodilyEvents.AnyAsync(x => x.CaseId == caseId && x.State == "Approved", token);

    private static async Task<IResult> ReadBodilyAsync(Guid caseId, string audience, HttpContext http, CancellationToken token)
    {
        var services = http.RequestServices;
        if (services.GetService<IBodilyEvidence>() is not { } authority) return Conflict("bodily_assessment_unavailable");
        var db = services.GetRequiredService<AsmDbContext>();
        var actor = Required(services.GetRequiredService<ICurrentTenant>());
        var clock = services.GetRequiredService<TimeProvider>();
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var shared = tx.GetDbTransaction();
        if (await services.GetRequiredService<ICaseDirectory>().LockAsync(caseId, shared, token)
            is not { State: Open, LossKind: "Bodily" or "Both" }
            || !await authority.CanReadAsync(actor, caseId, audience, shared, token)) return Unavailable();
        var last = await LatestBodilyAsync(db, caseId, token);
        if (audience == "Offer" && (last?.State != "Offered" || last.RecordedAt + AcceptanceWindow <= clock.GetUtcNow()
                || await DeclinedAsync(db, last, actor.AccountId, token))
            || audience == "Assignment" && (last?.AssessorId != actor.AccountId
                || last.State is "Submitted" or "Approved")) return Unavailable();
        if (audience != "Broker" && !await services.GetRequiredService<IAssessorEligibility>()
            .HasEligibleAssessorAsync(actor.TenantId, actor.AccountId, shared, token)) return Unavailable();
        bool previouslyApproved = last?.State is "Revoked" or "Terminated" && await HadApprovalAsync(db, caseId, token);
        await services.GetRequiredService<IDisclosureAudit>().RecordDisclosureAsync(new AuditEffect("Assessment.Bodily.Read",
            actor.AccountId, actor.TenantId, actor.OrganizationId, "Case", caseId) { AuditKind = "SensitiveAccess" }, token);
        await tx.CommitAsync(token);
        return BodilyResult(http, last, clock.GetUtcNow(), previouslyApproved);
    }

    private static async Task<IResult> WriteBodilyAsync(Guid caseId, string action, BodilyCommand body, HttpContext http,
        CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (KeyProblem(http, out string key) is { } invalid) return invalid;
        if (action == "Assign" ? body.TargetAssessorId == null || body.TargetAssessorId == Guid.Empty : body.TargetAssessorId != null)
            return new ApiProblem(400, "invalid_request");
        if (body.EvidenceId == Guid.Empty || body.EvidenceVersionId == Guid.Empty) return new ApiProblem(400, "invalid_request");
        if (http.Request.Headers.IfMatch.Count == 0) return new ApiProblem(428);
        var services = http.RequestServices;
        if (services.GetService<IBodilyEvidence>() is not { } authority) return Conflict("bodily_assessment_unavailable");
        var db = services.GetRequiredService<AsmDbContext>();
        var actor = Required(services.GetRequiredService<ICurrentTenant>());
        var cases = services.GetRequiredService<ICaseDirectory>();
        var clock = services.GetRequiredService<TimeProvider>();
        var ledger = services.GetRequiredService<IOperationLedger>();
        string operation = "Assessment.Bodily." + action;
        var scope = new IdempotencyScope(operation, ContractVersion, actor, $"case:{caseId:N}", key);
        var digest = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(body));
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var shared = tx.GetDbTransaction();
        string audience = action switch
        {
            "Accept" or "Decline" => "Offer", "Start" or "RequestDocuments" or "Resume" or "Submit" => "Assignment", _ => "Broker",
        };
        if (await cases.LockAsync(caseId, shared, token) is not { State: Open, LossKind: "Bodily" or "Both" }
            || !await authority.CanReadAsync(actor, caseId, audience, shared, token)) return Unavailable();
        var last = await LatestBodilyAsync(db, caseId, token);
        bool previouslyApproved = await HadApprovalAsync(db, caseId, token);
        if (audience != "Broker" && !await services.GetRequiredService<IAssessorEligibility>()
            .HasEligibleAssessorAsync(actor.TenantId, actor.AccountId, shared, token)) return Unavailable();
        if (await ledger.FindReceiptAsync(scope, token) is { } receipt)
        {
            var prior = action == "Decline" ? await db.BodilyEvents.AsNoTracking().SingleOrDefaultAsync(
                x => x.CaseId == caseId && x.AuthorityId == receipt.EffectId && x.ActorId == actor.AccountId && x.Action == action, token) : last;
            if (!CryptographicOperations.FixedTimeEquals(receipt.Fingerprint, digest) || prior?.AuthorityId != receipt.EffectId)
                return Conflict("idempotency_conflict");
            http.Response.Headers[ReplayedHeader] = "true";
            return BodilyResult(http, prior, clock.GetUtcNow(), previouslyApproved);
        }
        if (last == null && http.Request.Headers.IfMatch is not ["\"0\""]) return Stale();
        if (last != null && Precondition(http, last.RowVersion) is { } failed) return failed;
        var now = clock.GetUtcNow();
        var state = NextBodilyState(last, action, actor.AccountId, now, previouslyApproved);
        if (state == null) return Conflict("assessment_transition_unavailable");
        if (audience == "Offer" && await DeclinedAsync(db, last!, actor.AccountId, token)) return Unavailable();
        bool opening = action is "Assign" or "Offer" or "Reassess";
        if (opening && (await cases.FindForAssessmentAsync(caseId, token) is not { ReviewConfirmed: true }
            || (await AssessmentClosureCheck.FinancialBlockersAsync(db, caseId, token)).Count != 0))
            return Conflict("assessment_round_unresolved");
        if ((opening || action == "Correct") && !await services.GetRequiredService<IAssessorEligibility>()
            .HasEligibleAssessorAsync(actor.TenantId, action == "Correct" ? last!.AssessorId : body.TargetAssessorId, shared, token))
            return Conflict("assessor_ineligible");
        if (action == "Assign" && (body.TargetAssessorId == actor.AccountId ||
            await db.BodilyEvents.Where(x => x.CaseId == caseId && x.State == "Approved")
                .OrderByDescending(x => x.Sequence).Select(x => x.AssessorId).FirstOrDefaultAsync(token) == body.TargetAssessorId))
            return Conflict("different_assessor_required");

        if (action == "Submit" && await db.BodilyEvents.AnyAsync(x => x.Action == "Submit"
            && x.EvidenceId == body.EvidenceId && x.EvidenceVersionId == body.EvidenceVersionId, token))
            return Conflict("assessment_transition_unavailable");

        var proof = new BodilyScope(caseId, last?.RoundId, last?.Sequence ?? 0, last?.AssessorId, last?.ReportVersion ?? 0,
            last?.EvidenceId, last?.EvidenceVersionId, body.TargetAssessorId, action, body.EvidenceId, body.EvidenceVersionId);
        if (await authority.VerifyAsync(actor, proof, shared, token) is not Guid decision || decision == Guid.Empty
            || await db.BodilyEvents.AnyAsync(x => x.AuthorityId == decision, token))
            return Conflict("bodily_assessment_unavailable");
        now = clock.GetUtcNow();
        if (NextBodilyState(last, action, actor.AccountId, now, previouslyApproved) != state) return Conflict("offer_expired");
        // An individual decline advances the history sequence without changing anyone else's offer, ETag or deadline.
        int sequence = await db.BodilyEvents.Where(x => x.CaseId == caseId).MaxAsync(x => (int?)x.Sequence, token) ?? 0;
        bool newRound = opening && (last?.State != "Revoked" || last.ReportVersion > 0);
        var row = new BodilyEvent
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, Sequence = sequence + 1, Action = action,
            RoundId = newRound ? Guid.NewGuid() : last!.RoundId, State = state, ActorId = actor.AccountId,
            AssessorId = state switch
            {
                "Assigned" => body.TargetAssessorId ?? actor.AccountId,
                "Offered" or "Revoked" or "Declined" or "Terminated" => null,
                _ => last!.AssessorId,
            },
            EvidenceId = body.EvidenceId, EvidenceVersionId = body.EvidenceVersionId, AuthorityId = decision,
            RecordedAt = now, ReportVersion = newRound ? 0 : proof.ReportVersion + (action == "Submit" ? 1 : 0),
        };
        db.BodilyEvents.Add(row);
        await db.SaveChangesAsync(token);
        await RecordAsync(shared, actor, operation, "BodilyAssessment." + state, "BodilyAssessment", row.RoundId,
            row.RowVersion, services.GetRequiredService<IAuditTrail>(), ledger, token);
        if (!await ledger.TryRecordReceiptAsync(shared, scope,
            new IdempotencyReceipt(digest, "BodilyAssessment", decision, VersionOf(row.RowVersion)), token))
            return Conflict("operation_in_progress");
        await tx.CommitAsync(token);
        return BodilyResult(http, row, now, previouslyApproved);
    }
}
