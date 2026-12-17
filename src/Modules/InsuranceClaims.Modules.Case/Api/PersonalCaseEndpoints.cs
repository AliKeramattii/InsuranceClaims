using System.Data;
using InsuranceClaims.Modules.Case.Cases;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Case.Api;

internal static class PersonalCaseEndpoints
{
    private const int PageSize = 50;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        var cases = endpoints.MapGroup("/api/personal/cases");
        cases.MapGet("", ListAsync)
            .WithName("ListPersonalCases")
            .RequireAuthorization(AccessPolicies.Personal);
        cases.MapGet("{caseId:guid}", GetAsync)
            .WithName("GetPersonalCase")
            .RequireAuthorization(AccessPolicies.Personal);
    }

    private static async Task<IResult> ListAsync(int? offset, HttpContext http, CaseDbContext database,
        IDisclosureAudit audit, TimeProvider clock, CancellationToken token)
    {
        if (PersonalSessionScope.From(http) is not { } scope)
        {
            return new ApiProblem(StatusCodes.Status401Unauthorized);
        }
        if (offset is < 0 or > int.MaxValue - PageSize)
        {
            return new ApiProblem(StatusCodes.Status400BadRequest);
        }

        int start = offset ?? 0;
        // Keep the authorized rows stable until the disclosure evidence has been committed.
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        List<PersonalCaseResponse> items = await VisibleCases(database, scope.TenantId, scope.AccountId, clock.GetUtcNow())
            .Skip(start).Take(PageSize + 1).ToListAsync(token);
        int? nextOffset = items.Count > PageSize ? start + PageSize : null;
        if (nextOffset.HasValue)
        {
            items.RemoveAt(PageSize);
        }
        if (items.Count > 0)
        {
            await AuditReadAsync(audit, scope, "Case.ListPersonal", "CaseCollection", scope.TenantId, token);
        }
        await transaction.CommitAsync(token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items, nextOffset });
    }

    private static async Task<IResult> GetAsync(Guid caseId, HttpContext http, CaseDbContext database,
        IDisclosureAudit audit, TimeProvider clock, CancellationToken token)
    {
        if (PersonalSessionScope.From(http) is not { } scope)
        {
            return new ApiProblem(StatusCodes.Status401Unauthorized);
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        PersonalCaseResponse? item = await VisibleCases(database, scope.TenantId, scope.AccountId, clock.GetUtcNow(), caseId)
            .SingleOrDefaultAsync(token);
        http.Response.Headers.CacheControl = "no-store";
        if (item is null)
        {
            return new ApiProblem(StatusCodes.Status404NotFound);
        }

        await AuditReadAsync(audit, scope, "Case.ReadPersonal", "Case", caseId, token);
        await transaction.CommitAsync(token);
        return Results.Ok(item);
    }

    private static Task AuditReadAsync(IDisclosureAudit audit, PersonalSessionScope scope, string action,
        string resourceKind, Guid resourceId, CancellationToken token) =>
        audit.RecordDisclosureAsync(new AuditEffect(action, scope.AccountId, scope.TenantId, null, resourceKind, resourceId)
        {
            AuditKind = "SensitiveAccess",
        }, token);

    internal static IQueryable<PersonalCaseResponse> VisibleCases(CaseDbContext database, Guid tenantId, Guid accountId,
        DateTimeOffset now, Guid? caseId = null)
    {
        // Staff queries use a membership filter. This read-only path scopes every table to the
        // verified destination and joins only current grants for the authenticated personal account.
        var roles = database.CasePartyRoles.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(role => role.OwnerTenantId == tenantId && role.Role != PersonalCaseAccess.RepresentativeRole);
        var grants = PersonalCaseAccess.CurrentGrants(database, tenantId, accountId, now);
        var parties =
            from party in database.CaseParties.IgnoreQueryFilters([TenantIsolation.FilterName])
            where party.OwnerTenantId == tenantId && grants
                .Any(grant => grant.CaseId == party.CaseId && grant.PartyId == party.PartyId)
            select party;

        return PersonalCaseAccess.RegisteredCases(database, tenantId).AsSingleQuery()
            .Where(record => (caseId == null || record.CaseId == caseId)
                && parties.Any(party => party.CaseId == record.CaseId))
            .OrderByDescending(record => record.RegisteredAt).ThenBy(record => record.CaseId)
            .Select(record => new PersonalCaseResponse(record.CaseId,
                record.State == "Closed" ? "Closed" :
                record.State == "Open" || record.State == "DestinationReview" ? "InProgress" : "Inactive",
                parties.Where(party => party.CaseId == record.CaseId).OrderBy(party => party.PartyId)
                    .Select(party => new PersonalCaseParty(party.PartyId, party.Side,
                        roles.Where(role => role.CaseId == party.CaseId && role.PartyId == party.PartyId)
                            .OrderBy(role => role.Role).Select(role => role.Role).ToArray())).ToArray()));
    }
}

internal sealed record PersonalCaseResponse(Guid CaseId, string Status, IReadOnlyList<PersonalCaseParty> Parties);

internal sealed record PersonalCaseParty(Guid PartyId, string? Side, IReadOnlyList<string> Roles);
