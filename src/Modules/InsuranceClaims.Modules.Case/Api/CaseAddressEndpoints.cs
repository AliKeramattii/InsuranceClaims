using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace InsuranceClaims.Modules.Case.Api;

internal static partial class CaseEndpoints
{
    private static void MapAddressLookup(RouteGroupBuilder cases)
    {
        var addresses = cases.MapGroup("{caseId:guid}/location")
            .RequirePermission(TenantOperations.UpdateDraftCase)
            .RequireRateLimiting("case-address-lookup");
        addresses.MapPost("search", SearchCaseAddressAsync).WithName("SearchCaseAddress");
        addresses.MapPost("reverse", ReverseCaseAddressAsync).WithName("ReverseCaseAddress");
        addresses.MapPost("map", async (Guid caseId, HttpContext http, ICaseDirectory cases,
            ICaseAddressLookup lookup, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "private, no-store";
            if (await AuthorizeAddressLookupAsync(caseId, cases, tenant, audit, token) is { } refusal) return refusal;
            return await lookup.FrameAsync(token) is Uri frame ? Results.Ok(new { frame })
                : (IResult)AddressFailure(AddressLookupOutcome.NotConfigured);
        }).WithName("OpenCaseMap");
    }

    private static async Task<IResult> SearchCaseAddressAsync(Guid caseId, CaseAddressSearchInput input, HttpContext http,
        ICaseDirectory cases, ICaseAddressLookup lookup, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken token)
    {
        string? term = input.Term?.Trim();
        if (input.Center is not { } center || !center.IsValid()
            || term is not { Length: >= 2 and <= 200 } || term.Any(char.IsControl))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["addressSearch"] = ["A search term and valid center coordinates are required."],
            });
        }
        if (await AuthorizeAddressLookupAsync(caseId, cases, tenant, audit, token) is { } refusal)
        {
            return refusal;
        }
        var result = await lookup.SearchAsync(term, center, token);
        http.Response.Headers.CacheControl = "no-store";
        return result.Value is { } items ? Results.Ok(new { items }) : AddressFailure(result.Outcome);
    }

    private static async Task<IResult> ReverseCaseAddressAsync(Guid caseId, CaseMapPoint input, HttpContext http,
        ICaseDirectory cases, ICaseAddressLookup lookup, ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken token)
    {
        if (!input.IsValid())
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["point"] = ["Provide valid latitude and longitude."] });
        }
        if (await AuthorizeAddressLookupAsync(caseId, cases, tenant, audit, token) is { } refusal)
        {
            return refusal;
        }
        var result = await lookup.ReverseAsync(input, token);
        http.Response.Headers.CacheControl = "no-store";
        return result.Value is { } value ? Results.Ok(value) : AddressFailure(result.Outcome);
    }

    private static async Task<IResult?> AuthorizeAddressLookupAsync(Guid caseId, ICaseDirectory cases, ICurrentTenant tenant,
        IDisclosureAudit audit, CancellationToken token)
    {
        CaseStatus? parent = await cases.FindAsync(caseId, token);
        if (parent is null)
        {
            return Unavailable();
        }
        if (!parent.IsDraft)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "case_not_draft");
        }
        TenantContext actor = Required(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect("Case.AddressLookup", actor.AccountId, actor.TenantId,
            actor.OrganizationId, ResourceKind, caseId) { AuditKind = "SensitiveAccess" }, token);
        return null;
    }

    private static ApiProblem AddressFailure(AddressLookupOutcome outcome) => outcome switch
    {
        AddressLookupOutcome.NotFound => new(StatusCodes.Status404NotFound, "address_not_found"),
        AddressLookupOutcome.NotConfigured => new(StatusCodes.Status503ServiceUnavailable, "address_lookup_not_configured"),
        AddressLookupOutcome.RateLimited => new(StatusCodes.Status429TooManyRequests, "address_lookup_rate_limited"),
        _ => new(StatusCodes.Status503ServiceUnavailable, "address_lookup_unavailable"),
    };
}

internal sealed record CaseAddressSearchInput(string? Term, CaseMapPoint? Center);
