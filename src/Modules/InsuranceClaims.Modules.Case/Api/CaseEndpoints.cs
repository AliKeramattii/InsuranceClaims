using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Case.Api;

/// <summary>
/// The queries carry no tenant condition of their own: <see cref="CaseDbContext"/> applies it to
/// all of them, so a case of another tenant is indistinguishable from one that does not exist.
/// Contract: wwwroot/openapi/cases.json in the host.
/// </summary>
internal static class CaseEndpoints
{
    internal const int ListLimit = 100;

    internal static void Map(RouteGroupBuilder cases)
    {
        cases.MapGet("", ListAsync)
            .WithName("ListCases")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapGet("{caseId:guid}", GetAsync)
            .WithName("GetCase")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapPut("{caseId:guid}/accident-facts", UpdateAccidentFactsAsync)
            .WithName("UpdateCaseAccidentFacts")
            .RequirePermission(TenantOperations.UpdateDraftCase);
    }

    private static async Task<IResult> ListAsync(CaseDbContext database, CancellationToken cancellationToken)
    {
        List<CaseRecord> records = await database.CaseRecords.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.CaseId)
            .Take(ListLimit)
            .ToListAsync(cancellationToken);

        return Results.Ok(new CaseListResponse([.. records.Select(ToResponse)]));
    }

    private static async Task<IResult> GetAsync(
        Guid caseId, CaseDbContext database, CancellationToken cancellationToken)
    {
        CaseRecord? record = await database.CaseRecords.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);

        return record is null ? Unavailable() : Results.Ok(ToResponse(record));
    }

    private static async Task<IResult> UpdateAccidentFactsAsync(
        Guid caseId, AccidentFactsRequest request, CaseDbContext database, CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = Validate(request);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        CaseRecord? record = await database.CaseRecords
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (record is null)
        {
            return Unavailable();
        }

        if (record.State != "Draft")
        {
            return Conflict("case_not_draft");
        }

        record.AccidentKind = request.AccidentKind;
        record.LossKind = request.LossKind;
        record.AccidentOccurredAt = request.AccidentOccurredAt?.ToUniversalTime();
        record.ManualAddress = request.ManualAddress;

        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict("case_changed");
        }

        return Results.Ok(ToResponse(record));
    }

    private static Dictionary<string, string[]> Validate(AccidentFactsRequest request)
    {
        Dictionary<string, string[]> errors = [];
        if (request.AccidentKind is { } kind
            && (kind.Length is 0 or > 64 || kind.Any(c => !char.IsAsciiLetterOrDigit(c))))
        {
            errors["accidentKind"] = ["Must be 1 to 64 ASCII letters or digits."];
        }

        if (request.LossKind is not (null or "Financial" or "Bodily" or "Both"))
        {
            errors["lossKind"] = ["Must be Financial, Bodily or Both."];
        }

        if (request.ManualAddress is { Length: > 1000 })
        {
            errors["manualAddress"] = ["Must be at most 1000 characters."];
        }

        return errors;
    }

    /// <summary>The same answer for a missing case and for one the caller may not see.</summary>
    private static IResult Unavailable() =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, extensions: [new("code", "resource_unavailable")]);

    private static IResult Conflict(string code) =>
        Results.Problem(statusCode: StatusCodes.Status409Conflict, extensions: [new("code", code)]);

    private static CaseResponse ToResponse(CaseRecord record) => new(
        record.CaseId,
        record.State,
        record.CreatedAt,
        record.AccidentKind,
        record.LossKind,
        record.AccidentOccurredAt,
        record.ManualAddress);
}

internal sealed record CaseResponse(
    Guid CaseId,
    string State,
    DateTimeOffset CreatedAt,
    string? AccidentKind,
    string? LossKind,
    DateTimeOffset? AccidentOccurredAt,
    string? ManualAddress);

internal sealed record CaseListResponse(IReadOnlyList<CaseResponse> Items);

/// <summary>Replaces the accident facts of a draft. It has no tenant or owner field by design.</summary>
internal sealed record AccidentFactsRequest(
    string? AccidentKind,
    string? LossKind,
    DateTimeOffset? AccidentOccurredAt,
    string? ManualAddress);
