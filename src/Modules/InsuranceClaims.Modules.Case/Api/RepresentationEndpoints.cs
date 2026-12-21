using System.Data;
using InsuranceClaims.Modules.Case.Cases;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Case.Api;

internal static partial class CaseEndpoints
{
    private sealed record Application(Guid EvidenceId, Guid EvidenceVersionId);
    private sealed record RepresentationReview(Guid DecisionId, bool Revoke);
    private const string ReviewRepresentation = "Case.Representation.Review";
    private const string RevokeRepresentation = "Case.Representation.Revoke";

    private static async Task<IResult> RequestRepresentationAsync(Application body, HttpContext http,
        DbContextOptions<CaseDbContext> options, IBrokerageActivity brokerage, IAuditTrail audit,
        TimeProvider clock, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (PersonalSessionScope.From(http) is not { } actor || actor.TenantId == Guid.Empty) return Unavailable();
        if (body.EvidenceId == Guid.Empty || body.EvidenceVersionId == Guid.Empty
            || http.Request.Headers[IdempotencyKeyHeader] is not [{ } key]
            || !Guid.TryParseExact(key, "N", out var id) || id == Guid.Empty)
            return new ApiProblem(400, "invalid_request");

        await using var db = CaseDbContext.ForIntake(options, actor.TenantId);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var shared = tx.GetDbTransaction();
        if (!await brokerage.LockActiveAsync(actor.TenantId, shared, token)) return Unavailable();
        var existing = await db.Representations.FromSql($"""
            SELECT * FROM dbo.Case_Representation WITH (UPDLOCK)
            WHERE OwnerTenantId = {actor.TenantId} AND RequestId = {id}
            """).SingleOrDefaultAsync(token);
        if (existing != null)
        {
            if (existing.ApplicantId != actor.AccountId || existing.EvidenceId != body.EvidenceId
                || existing.EvidenceVersionId != body.EvidenceVersionId) return new ApiProblem(409, "idempotency_conflict");
            http.Response.Headers[ReplayedHeader] = "true";
        }
        else
        {
            if (await db.Representations.AnyAsync(x => x.ApplicantId == actor.AccountId
                && x.EvidenceId == body.EvidenceId && x.EvidenceVersionId == body.EvidenceVersionId, token))
                return new ApiProblem(409, "idempotency_conflict");
            db.Representations.Add(new Representation
            {
                OwnerTenantId = actor.TenantId, RequestId = id, ApplicantId = actor.AccountId,
                EvidenceId = body.EvidenceId, EvidenceVersionId = body.EvidenceVersionId, RequestedAt = clock.GetUtcNow(),
            });
            await db.SaveChangesAsync(token);
            await audit.AppendAsync(shared, new AuditEffect("Case.Representation.Request", actor.AccountId,
                actor.TenantId, null, "Representation", id), token);
        }
        await tx.CommitAsync(token);
        return Results.Json(new { requestId = id }, statusCode: 201);
    }

    internal static bool ValidDecision(RepresentationDecision decision, DateTimeOffset now) =>
        decision.Approved
            ? decision.EffectiveFrom is { } from && decision.ExpiresAt is { } until && until > from && until > now
            : decision.EffectiveFrom == null && decision.ExpiresAt == null;

    private static RepresentationScope ScopeOf(Representation row, Guid caseId, Guid partyId, string version, Guid decision) =>
        new(row.OwnerTenantId, row.RequestId, row.ApplicantId, row.EvidenceId, row.EvidenceVersionId,
            caseId, partyId, version, decision);

    private static async Task<IResult> ReviewRepresentationAsync(Guid caseId, Guid partyId, Guid requestId, RepresentationReview body,
        HttpContext http, CaseDbContext db, ICurrentTenant tenant, IFreshMfaEvidence fresh, IAuditTrail audit,
        TimeProvider clock, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (body.DecisionId == Guid.Empty) return new ApiProblem(400, "invalid_request");
        var actor = Required(tenant);
        string action = body.Revoke ? RevokeRepresentation : ReviewRepresentation;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
        var record = await LockOwnedCaseAsync(db, actor.TenantId, caseId, token);
        if (Precondition(record, http) is { } refusal) return refusal;
        if (!await fresh.IsValidAsync(http, action, token)) return new ApiProblem(403, "fresh_mfa_required");
        var row = await db.Representations.SingleOrDefaultAsync(x => x.RequestId == requestId, token);
        if (row == null || row.ApplicantId == actor.AccountId || row.RevokedAt != null) return Unavailable();
        string outcome;
        if (body.Revoke)
        {
            if (row.CaseId != caseId || row.PartyId != partyId || row.EffectiveFrom == null) return Unavailable();
            row.RevocationId = body.DecisionId;
            row.RevokedAt = clock.GetUtcNow();
            row.RevokedBy = actor.AccountId;
            outcome = "Revoked";
        }
        else
        {
            if (row.ReviewedAt != null || record!.RegisteredAt == null
                || !await db.CasePartyRoles.AnyAsync(x => x.CaseId == caseId && x.PartyId == partyId
                    && x.Role != PersonalCaseAccess.RepresentativeRole, token)) return Unavailable();
            var scope = ScopeOf(row, caseId, partyId, VersionOf(record), body.DecisionId);
            if (http.RequestServices.GetService<IRepresentationEvidence>() is not { } verifier
                || await verifier.ResolveTrackingAsync(scope, actor, tx.GetDbTransaction(), token) is not { } decision
                || !ValidDecision(decision, clock.GetUtcNow())
                || await db.Representations.AnyAsync(x => x.DecisionId == body.DecisionId, token))
                return MissingPersonalEvidence();
            row.CaseId = caseId;
            row.PartyId = partyId;
            row.ReviewerId = actor.AccountId;
            row.DecisionId = body.DecisionId;
            row.ReviewedAt = clock.GetUtcNow();
            row.EffectiveFrom = decision.EffectiveFrom?.ToUniversalTime();
            row.ExpiresAt = decision.ExpiresAt?.ToUniversalTime();
            outcome = decision.Approved ? "Approved" : "Rejected";
        }
        db.Entry(record!).Property(x => x.State).IsModified = true;
        await db.SaveChangesAsync(token);
        await audit.AppendAsync(tx.GetDbTransaction(), new AuditEffect(action, actor.AccountId, actor.TenantId,
            actor.OrganizationId, "Representation", requestId) { OutcomeCode = outcome, ResourceVersion = VersionOf(record!) }, token);
        await tx.CommitAsync(token);
        SetETag(http, VersionOf(record!));
        return Results.NoContent();
    }

    internal static bool CanTrack(Representation row, DateTimeOffset now) =>
        row.RevokedAt == null && row.ReviewedAt <= now && row.ReviewerId != null && row.ReviewerId != row.ApplicantId
        && row.EffectiveFrom <= now && now < row.ExpiresAt && row.CaseId != null && row.PartyId != null && row.DecisionId != null;

    private static async Task<IResult> TrackRepresentationAsync(Guid requestId, HttpContext http,
        DbContextOptions<CaseDbContext> options, IBrokerageActivity brokerage, IDisclosureAudit audit,
        TimeProvider clock, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (PersonalSessionScope.From(http) is not { } actor || actor.TenantId == Guid.Empty) return Unavailable();
        await using var db = CaseDbContext.ForIntake(options, actor.TenantId);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var shared = tx.GetDbTransaction();
        if (!await brokerage.LockActiveAsync(actor.TenantId, shared, token)) return Unavailable();
        var row = await db.Representations.AsNoTracking().SingleOrDefaultAsync(x => x.RequestId == requestId
            && x.ApplicantId == actor.AccountId, token);
        if (row == null) return Unavailable();
        var now = clock.GetUtcNow();
        string state = row.RevokedAt != null ? "Revoked" : row.ReviewedAt == null ? "Pending"
            : row.EffectiveFrom == null ? "Rejected" : now >= row.ExpiresAt ? "Expired"
            : now < row.EffectiveFrom ? "Scheduled" : "Unavailable";
        string? status = null;
        if (CanTrack(row, now) && http.RequestServices.GetService<IRepresentationEvidence>() is { } verifier)
        {
            var record = await db.CaseRecords.AsNoTracking().SingleOrDefaultAsync(x => x.CaseId == row.CaseId
                && x.RegisteredAt != null && db.CasePartyRoles.Any(r => r.CaseId == x.CaseId && r.PartyId == row.PartyId
                    && r.Role != PersonalCaseAccess.RepresentativeRole), token);
            if (record != null && await verifier.IsTrackingCurrentAsync(
                ScopeOf(row, record.CaseId, row.PartyId!.Value, VersionOf(record), row.DecisionId!.Value), shared, token)
                && CanTrack(row, clock.GetUtcNow()))
            {
                state = "Active";
                status = record.State switch { "Closed" => "Closed", "Open" or "DestinationReview" => "InProgress", _ => "Inactive" };
            }
        }
        await audit.RecordDisclosureAsync(new AuditEffect("Case.Representation.Read", actor.AccountId,
            actor.TenantId, null, "Representation", requestId) { AuditKind = "SensitiveAccess" }, token);
        await tx.CommitAsync(token);
        return Results.Ok(new { state, status, row.EffectiveFrom, row.ExpiresAt });
    }
}
