using System.Buffers.Text;
using System.Text.Json;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Case.Api;

internal static partial class CaseEndpoints
{
    private static async Task<IResult> SentAsync(HttpContext http, ICurrentInsurer current, CaseDbContext db,
        IOrganizationRelationshipAuthority links, IDisclosureAudit audit, CancellationToken token)
    {
        var actor = current.Context!;
        var active = await links.ListActiveRelationshipsForInsurerAsync(actor.OrganizationId, token);
        var ids = active.Select(x => x.RelationshipId).ToArray();
        var history = db.IntakeDecisions.IgnoreQueryFilters([TenantIsolation.FilterName]);
        var rows = await db.Intakes.IgnoreQueryFilters([TenantIsolation.FilterName]).AsNoTracking()
            .Where(x => x.InsurerOrganizationId == actor.OrganizationId && x.SenderAccountId == actor.AccountId
                && ids.Contains(x.RelationshipId!.Value))
            .OrderByDescending(x => x.SubmittedAt)
            .Select(x => new { x.IntakeId, x.OwnerTenantId, x.RelationshipId, x.ProposalVersionId, x.SubmittedAt, x.State,
                x.RegisteredCaseId,
                decidedAt = history
                    .Where(d => d.OwnerTenantId == x.OwnerTenantId && d.IntakeId == x.IntakeId)
                    .OrderByDescending(d => d.Sequence).Select(d => (DateTimeOffset?)d.RecordedAt).FirstOrDefault(),
            }).ToListAsync(token);
        var items = rows.Where(x => active.Any(a => a.BrokerageTenantId == x.OwnerTenantId
            && a.RelationshipId == x.RelationshipId && a.ProposalVersionId == x.ProposalVersionId))
            .Select(x => new { x.IntakeId, x.RelationshipId, x.SubmittedAt, x.State, x.RegisteredCaseId, x.decidedAt });
        await audit.RecordDisclosureAsync(new AuditEffect("Intake.ReadSent", actor.AccountId, null, actor.OrganizationId,
            "IntakeCollection", actor.OrganizationId) { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items });
    }

    private static async Task<IResult> ReceivedAsync(bool? probe, HttpContext http, ICurrentTenant tenant, CaseDbContext db,
        IOrganizationRelationshipAuthority links, IAuditTrail audit, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (probe == true) return Results.Ok(new { items = Array.Empty<object>() });
        var actor = Required(tenant);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var rows = await db.Intakes.AsNoTracking().Where(x => x.InsurerOrganizationId != null)
            .OrderByDescending(x => x.SubmittedAt).ToListAsync(token);
        var active = new Dictionary<Guid, OrganizationRelationshipEvidence?>();
        foreach (var insurer in rows.Select(x => x.InsurerOrganizationId!.Value).Distinct().Order())
            active.Add(insurer, await links.LockActiveAsync(actor.TenantId, insurer, tx.GetDbTransaction(), token));
        var decisions = (await db.IntakeDecisions.AsNoTracking().OrderBy(x => x.Sequence)
            .Select(x => new { x.IntakeId, x.Outcome, x.RecordedAt, x.Reason }).ToListAsync(token)).ToLookup(x => x.IntakeId);
        List<object> items = [];
        foreach (var row in rows)
        {
            var link = active[row.InsurerOrganizationId!.Value];
            if (!Matches(row, link)) continue;
            var input = JsonSerializer.Deserialize<RegistrationInput>(row.Original)!;
            items.Add(new { row.IntakeId, row.SubmittedAt, row.State, row.RegisteredCaseId,
                input.Facts.AccidentKind, input.Facts.LossKind, input.Facts.AccidentOccurredAt,
                link!.InsurerName, version = Base64Url.EncodeToString(row.RowVersion),
                decisions = decisions[row.IntakeId].Select(x => new { x.Outcome, x.RecordedAt, x.Reason }) });
        }
        await audit.AppendAsync(tx.GetDbTransaction(), new AuditEffect("Intake.ReadQueue", actor.AccountId,
            actor.TenantId, actor.OrganizationId, "IntakeCollection", actor.TenantId) { AuditKind = "SensitiveAccess" }, token);
        await tx.CommitAsync(token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items });
    }

    private static bool Matches(Intake row, OrganizationRelationshipEvidence? link) =>
        link != null && link.RelationshipId == row.RelationshipId && link.ProposalVersionId == row.ProposalVersionId;

    internal static bool AllowedDecision(string state, string? outcome) => state switch
    {
        "Pending" => outcome is "Accepted" or "Rejected" or "DestinationReview",
        "DestinationReview" => outcome is "Accepted" or "Rejected",
        _ => false,
    };

    private static async Task<IResult> DecideAsync(Guid intakeId, DecisionInput body, HttpContext http,
        ICurrentTenant tenant, CaseDbContext db, IOrganizationRelationshipAuthority links, IOperationLedger ledger,
        IAuditTrail audit, TimeProvider clock, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(body.Reason) || !IsOptionalText(body.Reason, 500))
            return new ApiProblem(400, "invalid_request");
        var actor = Required(tenant);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var shared = tx.GetDbTransaction();
        var row = await db.Intakes.FromSql($"""
            SELECT * FROM dbo.Case_Intake WITH (UPDLOCK)
            WHERE OwnerTenantId = {actor.TenantId} AND IntakeId = {intakeId}
            """).SingleOrDefaultAsync(token);
        if (row?.InsurerOrganizationId is not Guid insurer
            || !Matches(row, await links.LockActiveAsync(actor.TenantId, insurer, shared, token))) return Unavailable();
        if (http.Request.Headers.IfMatch.Count == 0) return new ApiProblem(428);
        if (http.Request.Headers.IfMatch is not [{ } tag] || tag != Quoted(Base64Url.EncodeToString(row.RowVersion)))
            return Stale();
        if (row.SenderAccountId == actor.AccountId || !AllowedDecision(row.State, body.Outcome))
            return new ApiProblem(409, "intake_decision_unavailable");

        var now = clock.GetUtcNow();
        db.IntakeDecisions.Add(new IntakeDecision
        {
            OwnerTenantId = actor.TenantId, IntakeId = intakeId, ActorAccountId = actor.AccountId,
            Sequence = row.State == "Pending" ? 1 : 2, RecordedAt = now, Outcome = body.Outcome, Reason = body.Reason.Trim(),
        });
        row.State = body.Outcome;
        if (row.State == "Accepted")
        {
            var input = JsonSerializer.Deserialize<RegistrationInput>(row.Original)!;
            if (IntakeErrors(input, now).Count != 0) return new ApiProblem(409, "intake_decision_unavailable");
            await RegisterIntakeAsync(db, row, input, actor.AccountId, actor.OrganizationId, now, shared, audit, ledger, token);
        }
        else
        {
            await db.SaveChangesAsync(token);
        }
        await audit.AppendAsync(shared, new AuditEffect("Intake." + row.State, actor.AccountId, actor.TenantId,
            actor.OrganizationId, "Intake", intakeId) { ResourceVersion = Base64Url.EncodeToString(row.RowVersion) }, token);
        await tx.CommitAsync(token);
        SetETag(http, Base64Url.EncodeToString(row.RowVersion));
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { row.IntakeId, row.State, row.RegisteredCaseId, row.SubmittedAt });
    }

    private sealed record DecisionInput(string Outcome, string Reason);
}
