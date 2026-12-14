using System.Security.Claims;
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
    internal const string RepresentativeRole = "Representative";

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
        TimeProvider clock, CancellationToken token)
    {
        if (ScopeOf(http) is not { } scope)
        {
            return new ApiProblem(StatusCodes.Status401Unauthorized);
        }
        if (offset is < 0 or > int.MaxValue - PageSize)
        {
            return new ApiProblem(StatusCodes.Status400BadRequest);
        }

        int start = offset ?? 0;
        List<PersonalCaseResponse> items = await VisibleCases(database, scope.TenantId, scope.AccountId, clock.GetUtcNow())
            .Skip(start).Take(PageSize + 1).ToListAsync(token);
        int? nextOffset = items.Count > PageSize ? start + PageSize : null;
        if (nextOffset.HasValue)
        {
            items.RemoveAt(PageSize);
        }
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items, nextOffset });
    }

    private static async Task<IResult> GetAsync(Guid caseId, HttpContext http, CaseDbContext database,
        TimeProvider clock, CancellationToken token)
    {
        if (ScopeOf(http) is not { } scope)
        {
            return new ApiProblem(StatusCodes.Status401Unauthorized);
        }

        PersonalCaseResponse? item = await VisibleCases(database, scope.TenantId, scope.AccountId, clock.GetUtcNow(), caseId)
            .SingleOrDefaultAsync(token);
        http.Response.Headers.CacheControl = "no-store";
        return item is null ? new ApiProblem(StatusCodes.Status404NotFound) : Results.Ok(item);
    }

    private static PersonalScope? ScopeOf(HttpContext http) =>
        http.Request.IsHttps && http.Features.Get<TenantRequestContext>() is { } destination
        && Guid.TryParse(http.User.FindFirstValue(SessionClaimTypes.AccountId), out Guid accountId)
        && accountId != Guid.Empty
            ? new(destination.TenantId, accountId) : null;

    internal static IQueryable<PersonalCaseResponse> VisibleCases(CaseDbContext database, Guid tenantId, Guid accountId,
        DateTimeOffset now, Guid? caseId = null)
    {
        // Staff queries use a membership filter. This read-only path scopes every table to the
        // verified destination and joins only current grants for the authenticated personal account.
        var roles = database.CasePartyRoles.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(role => role.OwnerTenantId == tenantId && role.Role != RepresentativeRole);
        var parties =
            from grant in database.PersonalCaseGrants.IgnoreQueryFilters([TenantIsolation.FilterName])
            join party in database.CaseParties.IgnoreQueryFilters([TenantIsolation.FilterName])
                on new { grant.OwnerTenantId, grant.CaseId, grant.PartyId }
                equals new { party.OwnerTenantId, party.CaseId, party.PartyId }
            where grant.OwnerTenantId == tenantId && grant.AccountId == accountId && grant.RevokedAt == null
                && grant.EffectiveFrom <= now && (grant.ExpiresAt == null || now < grant.ExpiresAt)
                && roles.Any(role => role.CaseId == party.CaseId && role.PartyId == party.PartyId)
            select party;

        return database.CaseRecords.IgnoreQueryFilters([TenantIsolation.FilterName]).AsNoTracking().AsSingleQuery()
            .Where(record => record.OwnerTenantId == tenantId && record.RegisteredAt != null && record.State != "Draft"
                && (caseId == null || record.CaseId == caseId)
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

    private sealed record PersonalScope(Guid TenantId, Guid AccountId);
}

internal sealed record PersonalCaseResponse(Guid CaseId, string Status, IReadOnlyList<PersonalCaseParty> Parties);

internal sealed record PersonalCaseParty(Guid PartyId, string? Side, IReadOnlyList<string> Roles);
