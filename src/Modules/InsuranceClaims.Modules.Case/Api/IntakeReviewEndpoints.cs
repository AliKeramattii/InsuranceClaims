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
    internal sealed record IntakeQuery(int? Offset, int? Limit, Guid? Id, string? State)
    {
        public int Skip => Offset ?? 0;
        public int Size => Limit ?? 100;
        public bool Valid => Skip >= 0 && Size is >= 1 and <= 100 && Skip <= int.MaxValue - Size
            && Id != Guid.Empty && State is null or "Pending" or "DestinationReview" or "Accepted" or "Rejected";

        internal IQueryable<Intake> Filter(IQueryable<Intake> rows)
        {
            if (Id != null) rows = rows.Where(x => x.IntakeId == Id);
            if (State != null) rows = rows.Where(x => x.State == State);
            return rows;
        }

        internal IQueryable<Intake> Page(IQueryable<Intake> rows) =>
            rows.OrderByDescending(x => x.SubmittedAt).ThenBy(x => x.IntakeId).ThenBy(x => x.OwnerTenantId)
                .Skip(Skip).Take(Size + 1);
    }

    private static async Task<IResult> SentAsync([AsParameters] IntakeQuery query, HttpContext http, ICurrentInsurer current, CaseDbContext db,
        IOrganizationRelationshipAuthority links, IDisclosureAudit audit, CancellationToken token)
    {
        if (!query.Valid) return new ApiProblem(400, "invalid_request");
        var actor = current.Context!;
        var active = await links.ListActiveRelationshipsForInsurerAsync(actor.OrganizationId, token);
        var keys = active.Select(x => $"{x.BrokerageTenantId:D}:{x.RelationshipId:D}:{x.ProposalVersionId:D}").ToArray();
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var history = db.IntakeDecisions.IgnoreQueryFilters([TenantIsolation.FilterName]);
        var visible = db.Intakes.IgnoreQueryFilters([TenantIsolation.FilterName]).AsNoTracking()
            .Where(x => x.InsurerOrganizationId == actor.OrganizationId && x.SenderAccountId == actor.AccountId
                && keys.Contains(x.OwnerTenantId.ToString().ToLower() + ":" + x.RelationshipId!.Value.ToString().ToLower()
                    + ":" + x.ProposalVersionId!.Value.ToString().ToLower()));
        var rows = await query.Page(query.Filter(visible))
            .Select(x => new { x.IntakeId, x.OwnerTenantId, x.RelationshipId, x.ProposalVersionId, x.SubmittedAt, x.State,
                x.RegisteredCaseId,
                decisions = history
                    .Where(d => d.OwnerTenantId == x.OwnerTenantId && d.IntakeId == x.IntakeId)
                    .OrderBy(d => d.Sequence).Select(d => new { d.Outcome, d.RecordedAt }).ToArray(),
            }).ToListAsync(token);
        // Revalidate the exact relationship under lock before disclosing a receipt or its timeline.
        var page = rows.Take(query.Size).ToArray();
        foreach (var tenantId in page.Select(x => x.OwnerTenantId).Distinct().Order())
        {
            var link = await links.LockActiveAsync(tenantId, actor.OrganizationId, tx.GetDbTransaction(), token);
            if (link == null || page.Any(x => x.OwnerTenantId == tenantId &&
                (x.RelationshipId != link.RelationshipId || x.ProposalVersionId != link.ProposalVersionId)))
                return new ApiProblem(409, "intake_relationship_changed");
        }
        var items = page.Select(x => new { x.IntakeId, x.RelationshipId, x.SubmittedAt, x.State, x.RegisteredCaseId,
            decidedAt = x.decisions.LastOrDefault()?.RecordedAt, x.decisions }).ToArray();
        await audit.RecordDisclosureAsync(new AuditEffect("Intake.ReadSent", actor.AccountId, null, actor.OrganizationId,
            "IntakeCollection", actor.OrganizationId) { AuditKind = "SensitiveAccess" }, token);
        await tx.CommitAsync(token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items, nextOffset = rows.Count > query.Size ? (int?)(query.Skip + query.Size) : null });
    }

    private static async Task<IResult> ReceivedAsync([AsParameters] IntakeQuery query, bool? probe, HttpContext http, ICurrentTenant tenant, CaseDbContext db,
        IOrganizationRelationshipAuthority links, IDisclosureAudit audit, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!query.Valid) return new ApiProblem(400, "invalid_request");
        if (probe == true) return Results.Ok(new { items = Array.Empty<object>() });
        var actor = Required(tenant);
        await using var tx = await db.Database.BeginTransactionAsync(token);
        var candidates = query.Filter(db.Intakes.AsNoTracking().Where(x => x.InsurerOrganizationId != null));
        var insurers = await candidates.Select(x => x.InsurerOrganizationId!.Value).Distinct().Order().ToListAsync(token);
        var active = new Dictionary<Guid, OrganizationRelationshipEvidence?>();
        foreach (var insurer in insurers)
            active.Add(insurer, await links.LockActiveAsync(actor.TenantId, insurer, tx.GetDbTransaction(), token));
        var keys = active.Where(x => x.Value != null)
            .Select(x => $"{x.Key:D}:{x.Value!.RelationshipId:D}:{x.Value.ProposalVersionId:D}").ToArray();
        var rows = await query.Page(candidates.Where(x => keys.Contains(x.InsurerOrganizationId!.Value.ToString().ToLower()
            + ":" + x.RelationshipId!.Value.ToString().ToLower() + ":" + x.ProposalVersionId!.Value.ToString().ToLower())))
            .ToListAsync(token);
        var ids = rows.Take(query.Size).Select(x => x.IntakeId).ToArray();
        var decisions = (await db.IntakeDecisions.AsNoTracking().Where(x => ids.Contains(x.IntakeId)).OrderBy(x => x.Sequence)
            .Select(x => new { x.IntakeId, x.Outcome, x.RecordedAt, x.Reason }).ToListAsync(token)).ToLookup(x => x.IntakeId);
        List<object> items = [];
        foreach (var row in rows.Take(query.Size))
        {
            var link = active[row.InsurerOrganizationId!.Value];
            if (!Matches(row, link)) continue;
            var input = JsonSerializer.Deserialize<RegistrationInput>(row.Original)!;
            items.Add(new { row.IntakeId, row.SubmittedAt, row.State, row.RegisteredCaseId,
                input.Facts.AccidentKind, input.Facts.LossKind, input.Facts.AccidentOccurredAt,
                link!.InsurerName, version = Base64Url.EncodeToString(row.RowVersion),
                decisions = decisions[row.IntakeId].Select(x => new { x.Outcome, x.RecordedAt, x.Reason }) });
        }
        await audit.RecordDisclosureAsync(new AuditEffect("Intake.ReadQueue", actor.AccountId,
            actor.TenantId, actor.OrganizationId, "IntakeCollection", actor.TenantId) { AuditKind = "SensitiveAccess" }, token);
        await tx.CommitAsync(token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items, nextOffset = rows.Count > query.Size ? (int?)(query.Skip + query.Size) : null });
    }

    /// <summary>
    /// How many intakes of the queue still wait for a decision. A number only, like the case summary: it opens no
    /// intake, so it takes no lock and records no disclosure. Reading the queue itself still does both.
    /// </summary>
    private static async Task<IResult> ReceivedSummaryAsync(HttpContext http, ICurrentTenant tenant, CaseDbContext db,
        IOrganizationRelationshipAuthority links, CancellationToken token)
    {
        http.Response.Headers.CacheControl = "no-store";
        var active = await links.ListActiveRelationshipsForBrokerageAsync(Required(tenant).TenantId, token);
        var keys = active.Select(x => $"{x.InsurerOrganizationId:D}:{x.RelationshipId:D}:{x.ProposalVersionId:D}").ToArray();
        int waiting = await db.Intakes.AsNoTracking().CountAsync(x => x.InsurerOrganizationId != null
            && (x.State == "Pending" || x.State == "DestinationReview")
            && keys.Contains(x.InsurerOrganizationId!.Value.ToString().ToLower() + ":" + x.RelationshipId!.Value.ToString().ToLower()
                + ":" + x.ProposalVersionId!.Value.ToString().ToLower()), token);
        return Results.Ok(new { waiting });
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
