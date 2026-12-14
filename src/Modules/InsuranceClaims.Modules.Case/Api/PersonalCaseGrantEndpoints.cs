using System.Data.Common;
using InsuranceClaims.Modules.Case.Cases;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Case.Api;

internal static partial class CaseEndpoints
{
    internal const string ApprovePersonalGrant = "Case.PersonalGrant.Approve";
    internal const string RevokePersonalGrant = "Case.PersonalGrant.Revoke";
    private const string PersonalGrantResource = "PersonalCaseGrant";

    private static void MapPersonalGrants(RouteGroupBuilder cases)
    {
        cases.MapPost("{caseId:guid}/parties/{partyId:guid}/personal-grants", ApprovePersonalGrantAsync)
            .WithName("ApprovePersonalCaseGrant")
            .RequirePermission(TenantOperations.ManagePersonalCaseGrants);
        cases.MapPost("{caseId:guid}/parties/{partyId:guid}/personal-grants/revoke", RevokePersonalGrantAsync)
            .WithName("RevokePersonalCaseGrant")
            .RequirePermission(TenantOperations.ManagePersonalCaseGrants);
    }

    private static async Task<IResult> ApprovePersonalGrantAsync(Guid caseId, Guid partyId, PersonalGrantInput input,
        HttpContext http, CaseDbContext database, ICurrentTenant tenant, IFreshMfaEvidence fresh, IAuditTrail audit,
        TimeProvider clock, CancellationToken token)
    {
        if (input.EvidenceId == Guid.Empty)
        {
            return Invalid("evidenceId", "A verified evidence reference is required.");
        }

        TenantContext actor = Required(tenant);
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        CaseRecord? record = await LockGrantCaseAsync(database, actor.TenantId, caseId, token);
        if (Precondition(record, http) is { } refusal)
        {
            return refusal;
        }
        if (record!.RegisteredAt is null || record.State == Draft)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "case_not_registered");
        }
        if (!await database.CaseParties.AnyAsync(party => party.CaseId == caseId && party.PartyId == partyId, token))
        {
            return Unavailable();
        }
        if (!await database.CasePartyRoles.AnyAsync(role => role.CaseId == caseId && role.PartyId == partyId
            && role.Role != PersonalCaseAccess.RepresentativeRole, token))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "direct_case_party_required");
        }
        if (await database.PersonalCaseGrants.AnyAsync(grant => grant.EvidenceId == input.EvidenceId
            || (grant.CaseId == caseId && grant.PartyId == partyId && grant.RevokedAt == null), token))
        {
            return GrantConflict();
        }
        if (http.RequestServices.GetService<IPersonalCaseEvidence>() is not { } verifier)
        {
            return MissingPersonalEvidence();
        }
        if (!await fresh.IsValidAsync(http, ApprovePersonalGrant, token))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }

        DbTransaction shared = transaction.GetDbTransaction();
        var review = new PersonalCaseReview(actor.TenantId, caseId, partyId, VersionOf(record),
            actor.AccountId, actor.MembershipId, input.EvidenceId);
        VerifiedPersonalCaseEvidence? evidence = await verifier.ResolveAsync(review, shared, token);
        DateTimeOffset now = clock.GetUtcNow();
        if (evidence is null || evidence.AccountId == Guid.Empty || evidence.AccountId == actor.AccountId
            || evidence.DecisionReference == Guid.Empty
            || evidence.ExpiresAt <= now)
        {
            return MissingPersonalEvidence();
        }

        var grant = new PersonalCaseGrant
        {
            OwnerTenantId = actor.TenantId,
            CaseId = caseId,
            PartyId = partyId,
            GrantId = Guid.NewGuid(),
            AccountId = evidence.AccountId,
            ApprovedByAccountId = actor.AccountId,
            EvidenceId = input.EvidenceId,
            DecisionReference = evidence.DecisionReference,
            EffectiveFrom = now,
            ExpiresAt = evidence.ExpiresAt?.ToUniversalTime(),
        };
        database.PersonalCaseGrants.Add(grant);
        database.Entry(record).Property(x => x.State).IsModified = true;
        try
        {
            await database.SaveChangesAsync(token);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return GrantConflict();
        }

        await RecordPersonalGrantEffectAsync(shared, actor, grant, ApprovePersonalGrant, "Approved", VersionOf(record), audit, token);
        await transaction.CommitAsync(token);
        SetETag(http, VersionOf(record));
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { grant.GrantId, grant.PartyId, grant.EffectiveFrom, grant.ExpiresAt });
    }

    private static async Task<IResult> RevokePersonalGrantAsync(Guid caseId, Guid partyId, PersonalRevokeInput input,
        HttpContext http, CaseDbContext database, ICurrentTenant tenant, IFreshMfaEvidence fresh, IAuditTrail audit,
        TimeProvider clock, CancellationToken token)
    {
        if (input.DecisionReference == Guid.Empty)
        {
            return Invalid("decisionReference", "A reference to the recorded revocation decision is required.");
        }

        TenantContext actor = Required(tenant);
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        CaseRecord? record = await LockGrantCaseAsync(database, actor.TenantId, caseId, token);
        if (Precondition(record, http) is { } refusal)
        {
            return refusal;
        }
        PersonalCaseGrant? grant = await database.PersonalCaseGrants
            .SingleOrDefaultAsync(grant => grant.CaseId == caseId && grant.PartyId == partyId && grant.RevokedAt == null, token);
        if (grant is null)
        {
            return Unavailable();
        }
        if (!await fresh.IsValidAsync(http, RevokePersonalGrant, token))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "fresh_mfa_required");
        }

        grant.RevokedAt = RevocationTime(grant, clock.GetUtcNow());
        grant.RevocationReference = input.DecisionReference;
        database.Entry(record!).Property(x => x.State).IsModified = true;
        await database.SaveChangesAsync(token);
        await RecordPersonalGrantEffectAsync(transaction.GetDbTransaction(), actor, grant, RevokePersonalGrant, "Revoked",
            VersionOf(record!), audit, token);
        await transaction.CommitAsync(token);
        SetETag(http, VersionOf(record!));
        http.Response.Headers.CacheControl = "no-store";
        return Results.NoContent();
    }

    private static Task<CaseRecord?> LockGrantCaseAsync(CaseDbContext database, Guid tenantId, Guid caseId,
        CancellationToken token) => database.CaseRecords.FromSql($"""
            SELECT * FROM dbo.Case_CaseRecord WITH (UPDLOCK)
            WHERE OwnerTenantId = {tenantId} AND CaseId = {caseId}
            """).SingleOrDefaultAsync(token);

    private static async Task RevokeChangedPartyGrantsAsync(CaseDbContext database, CaseRecord record,
        IReadOnlyList<PartyResponse> before, IReadOnlyList<PartyResponse> after, TenantContext actor,
        DbTransaction transaction, IAuditTrail audit, TimeProvider clock, CancellationToken token)
    {
        Guid[] changed = [.. before.Where(old => !after.Any(current => current.PartyId == old.PartyId
            && current.FullName == old.FullName && current.Mobile == old.Mobile && current.Side == old.Side
            && current.VehiclePosition == old.VehiclePosition && current.Roles.ToHashSet().SetEquals(old.Roles)))
            .Select(party => party.PartyId)];
        if (changed.Length == 0)
        {
            return;
        }
        List<PersonalCaseGrant> grants = await database.PersonalCaseGrants
            .Where(grant => grant.CaseId == record.CaseId && changed.Contains(grant.PartyId) && grant.RevokedAt == null)
            .ToListAsync(token);
        DateTimeOffset now = clock.GetUtcNow();
        foreach (PersonalCaseGrant grant in grants)
        {
            grant.RevokedAt = RevocationTime(grant, now);
            await RecordPersonalGrantEffectAsync(transaction, actor, grant, RevokePersonalGrant, "PartyChanged",
                VersionOf(record), audit, token);
        }
    }

    private static DateTimeOffset RevocationTime(PersonalCaseGrant grant, DateTimeOffset now) =>
        now < grant.EffectiveFrom ? grant.EffectiveFrom : now;

    private static Task RecordPersonalGrantEffectAsync(DbTransaction transaction, TenantContext actor,
        PersonalCaseGrant grant, string action, string outcome, string version, IAuditTrail audit, CancellationToken token) =>
        audit.AppendAsync(transaction, new AuditEffect(action, actor.AccountId, actor.TenantId, actor.OrganizationId,
            PersonalGrantResource, grant.GrantId) { OutcomeCode = outcome, ResourceVersion = version }, token);

    private static ApiProblem GrantConflict() => new(StatusCodes.Status409Conflict, "personal_case_grant_conflict");

    private static ApiProblem MissingPersonalEvidence() =>
        new(StatusCodes.Status409Conflict, "personal_case_evidence_unavailable");
}

internal sealed record PersonalGrantInput(Guid EvidenceId);

internal sealed record PersonalRevokeInput(Guid DecisionReference);
