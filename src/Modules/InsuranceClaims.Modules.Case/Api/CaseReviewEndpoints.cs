using System.Text.Json;
using System.Text.Json.Serialization;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Case.Api;

/// <summary>
/// The review of a case: the filters of the case list, review readiness and its confirmation by an
/// operator, hints for duplicates and the broker's decision. Readiness is not a case state.
/// </summary>
internal static partial class CaseEndpoints
{
    internal const int CandidateLimit = 20;

    /// <summary>Q-013 is open: how far apart two accident times may be and still be a hint.</summary>
    internal static readonly TimeSpan SameAccidentWindow = TimeSpan.FromHours(24);

    private const string Ready = "Ready";
    private const string NotConfirmed = "NotConfirmed";

    internal static readonly IReadOnlyList<string> States =
        ["Draft", "Open", "DestinationReview", "Duplicate", "Cancelled", "Closed"];

    private static void MapReview(RouteGroupBuilder cases)
    {
        cases.MapGet("{caseId:guid}/review", GetReviewAsync)
            .WithName("GetCaseReview")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapPost("{caseId:guid}/review/confirm", ConfirmAsync)
            .WithName("ConfirmCaseReview")
            .RequirePermission(TenantOperations.ConfirmCaseReview);
        cases.MapPost("{caseId:guid}/duplicate", MarkDuplicateAsync)
            .WithName("MarkCaseDuplicate")
            .RequirePermission(TenantOperations.ResolveDuplicateCase);
        cases.MapGet("{caseId:guid}/duplicate-candidates", CandidatesAsync)
            .WithName("ListDuplicateCandidates")
            .RequirePermission(TenantOperations.ReadCase);
    }

    internal static Dictionary<string, string[]> ValidateFilters(string? state, string? reviewReadiness)
    {
        Dictionary<string, string[]> errors = [];
        if (state is not null && !States.Contains(state, StringComparer.Ordinal))
        {
            errors["state"] = ["Must be a case state."];
        }

        if (reviewReadiness is not (null or Ready or NotConfirmed))
        {
            errors["reviewReadiness"] = ["Must be NotConfirmed or Ready."];
        }

        return errors;
    }

    internal static IQueryable<CaseRecord> Filtered(CaseDbContext database, string? state, string? reviewReadiness)
    {
        IQueryable<CaseRecord> records = database.CaseRecords.AsNoTracking();
        if (state is not null)
        {
            records = records.Where(x => x.State == state);
        }

        return reviewReadiness switch
        {
            Ready => records.Where(x => database.CaseReviews.Any(review => review.CaseId == x.CaseId)),
            NotConfirmed => records.Where(x => !database.CaseReviews.Any(review => review.CaseId == x.CaseId)),
            _ => records,
        };
    }

    private static async Task<IResult> GetReviewAsync(
        Guid caseId, HttpContext http, CaseDbContext database, IAuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        CaseRecord? record = await database.CaseRecords.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (record is null)
        {
            return Unavailable();
        }

        CaseReview? review = await database.CaseReviews.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        async Task<bool> AllowsAsync(TenantOperation operation) =>
            (await authorization.AuthorizeAsync(http.User, http, new TenantPermissionRequirement(operation))).Succeeded;

        CaseReviewPermissions permissions = new(
            await AllowsAsync(TenantOperations.UpdateCaseDetails),
            await AllowsAsync(TenantOperations.CorrectCaseRegistration),
            await AllowsAsync(TenantOperations.ConfirmCaseReview),
            await AllowsAsync(TenantOperations.ResolveDuplicateCase),
            await AllowsAsync(TenantOperations.ManageDocumentRequests));

        http.Response.Headers.CacheControl = "no-store";
        SetETag(http, VersionOf(record));
        return Results.Ok(new CaseReviewResponse(
            caseId,
            review is null ? NotConfirmed : Ready,
            review?.ConfirmedAt,
            review?.ConfirmedByAccountId,
            review?.Note,
            permissions));
    }

    /// <summary>A human decision that offers nothing to anyone. Open document requests do not prevent it.</summary>
    private static async Task<IResult> ConfirmAsync(
        Guid caseId,
        ConfirmReviewRequest request,
        HttpContext http,
        CaseDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request.Note is not null && !IsOptionalText(request.Note, 500))
        {
            return Invalid("note", "Must be 1 to 500 characters when present.");
        }

        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        CaseRecord? record = await LockedAsync(database, caseId, cancellationToken);
        if (Precondition(record, http) is { } refusal)
        {
            return refusal;
        }

        if (record!.State != Open)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "case_not_open");
        }

        if (await database.CaseReviews.AnyAsync(x => x.CaseId == caseId, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "review_already_confirmed");
        }

        TenantContext actor = Required(tenant);
        DateTimeOffset now = clock.GetUtcNow();
        CaseReview review = new()
        {
            OwnerTenantId = record.OwnerTenantId,
            CaseId = caseId,
            ConfirmedAt = now,
            ConfirmedByAccountId = actor.AccountId,
            Note = request.Note?.Trim(),
        };
        database.CaseReviews.Add(review);
        database.Entry(record).Property(x => x.State).IsModified = true;
        database.CaseHistory.Add(Decision(
            record, "ReviewConfirmed", record.State, """{"reviewReadiness":"Ready"}""", actor, now));
        await database.SaveChangesAsync(cancellationToken);
        await RecordEffectAsync(
            transaction.GetDbTransaction(), record, "Case.ConfirmReview", "Case.ReviewConfirmed", actor, audit,
            ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        SetETag(http, VersionOf(record));
        return Results.Ok(new CaseReviewResponse(
            caseId, Ready, review.ConfirmedAt, review.ConfirmedByAccountId, review.Note));
    }

    /// <summary>Open becomes Duplicate. Nothing is merged, moved or deleted.</summary>
    private static async Task<IResult> MarkDuplicateAsync(
        Guid caseId,
        DuplicateRequest request,
        HttpContext http,
        CaseDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        [FromKeyedServices(CaseDuplicateDependency.Assessment)] ICaseDuplicateCheck assessments,
        [FromKeyedServices(CaseDuplicateDependency.Claim)] ICaseDuplicateCheck claims,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = ValidateDuplicate(request);
        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        Guid originalId = request.OriginalCaseId!.Value;
        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        // Both rows are locked, always in the same order, so two decisions cannot point at each other.
        Dictionary<Guid, CaseRecord?> locked = [];
        foreach (Guid id in new[] { caseId, originalId }.Distinct().Order())
        {
            locked[id] = await LockedAsync(database, id, cancellationToken);
        }

        CaseRecord? record = locked[caseId];
        if (Precondition(record, http) is { } refusal)
        {
            return refusal;
        }

        if (record!.State != Open)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "case_not_open");
        }

        // A case of another tenant is as missing as one that does not exist.
        if (originalId == caseId || locked[originalId]?.State != Open)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "duplicate_target_unavailable");
        }

        // New assessment rounds and claim drafts lock the same case before writing.
        // Keep the case active when existing work needs a human disposition under Q-013.
        var shared = transaction.GetDbTransaction();
        if (await database.CaseDuplicates.AnyAsync(x => x.OriginalCaseId == caseId, cancellationToken)
            || await assessments.HasHistoryAsync(caseId, shared, cancellationToken)
            || await claims.HasHistoryAsync(caseId, shared, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "duplicate_history_requires_review");
        }

        TenantContext actor = Required(tenant);
        DateTimeOffset now = clock.GetUtcNow();
        database.CaseDuplicates.Add(new CaseDuplicate
        {
            OwnerTenantId = record.OwnerTenantId,
            CaseId = caseId,
            OriginalCaseId = originalId,
            Reason = request.Reason!.Trim(),
            DecidedAt = now,
            DecidedByAccountId = actor.AccountId,
        });
        record.State = "Duplicate";
        database.CaseHistory.Add(Decision(
            record, "MarkedDuplicate", Open,
            JsonSerializer.Serialize(new { originalCaseId = originalId, reason = request.Reason.Trim() }),
            actor, now));
        await database.SaveChangesAsync(cancellationToken);
        await RecordEffectAsync(
            shared, record, "Case.MarkDuplicate", "Case.MarkedDuplicate", actor, audit,
            ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        SetETag(http, VersionOf(record));
        return Results.Ok(await FullResponseAsync(database, record, cancellationToken));
    }

    internal static Dictionary<string, string[]> ValidateDuplicate(DuplicateRequest request)
    {
        Dictionary<string, string[]> errors = [];
        if (request.OriginalCaseId is null)
        {
            errors["originalCaseId"] = ["Required."];
        }

        if (request.Reason is null || !IsOptionalText(request.Reason, 500))
        {
            errors["reason"] = ["Required, 1 to 500 characters."];
        }

        return errors;
    }

    /// <summary>The case with an update lock held until the transaction ends. The tenant filter still applies.</summary>
    private static Task<CaseRecord?> LockedAsync(
        CaseDbContext database, Guid caseId, CancellationToken cancellationToken) =>
        database.CaseRecords
            .FromSql($"SELECT * FROM dbo.Case_CaseRecord WITH (UPDLOCK) WHERE CaseId = {caseId}")
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>404, 428 or 412 in that order; null when the caller holds the current version.</summary>
    private static ApiProblem? Precondition(CaseRecord? record, HttpContext http)
    {
        if (record is null)
        {
            return Unavailable();
        }

        var ifMatch = http.Request.Headers.IfMatch;
        if (ifMatch.Count == 0)
        {
            return new ApiProblem(StatusCodes.Status428PreconditionRequired);
        }

        return ifMatch.Count == 1 && string.Equals(ifMatch[0], Quoted(VersionOf(record)), StringComparison.Ordinal)
            ? null
            : Stale();
    }

    private static CaseHistory Decision(
        CaseRecord record, string changeKind, string beforeState, string facts, TenantContext actor,
        DateTimeOffset now) => new()
        {
            OwnerTenantId = record.OwnerTenantId,
            CaseId = record.CaseId,
            ChangeId = Guid.NewGuid(),
            ChangeKind = changeKind,
            BeforeState = beforeState,
            AfterState = record.State,
            BeforeAfterFacts = facts,
            ActorAccountId = actor.AccountId,
            ActingOrganizationId = actor.OrganizationId,
            OccurredAt = now,
        };

    /// <summary>
    /// A hint for a human, never a decision. Q-013 is open; a case is a candidate when the registrant's
    /// mobile is the same, or when both the accident time is close and a vehicle model is the same.
    /// Cancelled cases and those already marked as duplicates are left out.
    /// </summary>
    private static async Task<IResult> CandidatesAsync(
        Guid caseId, CaseDbContext database, CancellationToken cancellationToken)
    {
        CaseRecord? record = await database.CaseRecords.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (record is null)
        {
            return Unavailable();
        }

        List<string> models = await database.CaseVehicles.AsNoTracking()
            .Where(x => x.CaseId == caseId).Select(x => x.VehicleModel).ToListAsync(cancellationToken);
        string? mobile = record.RegistrantMobile;
        DateTimeOffset? from = record.AccidentOccurredAt - SameAccidentWindow;
        DateTimeOffset? until = record.AccidentOccurredAt + SameAccidentWindow;

        List<CaseRecord> found = await database.CaseRecords.AsNoTracking()
            .Where(x => x.CaseId != caseId && x.State != "Duplicate" && x.State != "Cancelled")
            .Where(x => (mobile != null && x.RegistrantMobile == mobile)
                || (from != null && x.AccidentOccurredAt >= from && x.AccidentOccurredAt <= until
                    && database.CaseVehicles.Any(v => v.CaseId == x.CaseId && models.Contains(v.VehicleModel))))
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.CaseId)
            .Take(CandidateLimit)
            .ToListAsync(cancellationToken);

        Guid[] ids = [.. found.Select(x => x.CaseId)];
        HashSet<Guid> sameModel = [.. await database.CaseVehicles.AsNoTracking()
            .Where(x => ids.Contains(x.CaseId) && models.Contains(x.VehicleModel))
            .Select(x => x.CaseId)
            .ToListAsync(cancellationToken)];

        return Results.Ok(new DuplicateCandidateListResponse(
        [
            .. found.Select(x => new DuplicateCandidateResponse(
                x.CaseId,
                x.State,
                x.CreatedAt,
                x.AccidentOccurredAt,
                MatchedOn(
                    mobile is not null && x.RegistrantMobile == mobile,
                    from is not null && x.AccidentOccurredAt >= from && x.AccidentOccurredAt <= until,
                    sameModel.Contains(x.CaseId)))),
        ]));
    }

    private static IReadOnlyList<string> MatchedOn(bool mobile, bool time, bool model) =>
    [
        .. new[] { (mobile, "RegistrantMobile"), (time, "AccidentTime"), (model, "VehicleModel") }
            .Where(x => x.Item1).Select(x => x.Item2),
    ];
}

internal sealed record ConfirmReviewRequest(string? Note);

internal sealed record DuplicateRequest(Guid? OriginalCaseId, string? Reason);

internal sealed record CaseReviewResponse(
    Guid CaseId,
    string ReviewReadiness,
    DateTimeOffset? ConfirmedAt,
    Guid? ConfirmedByAccountId,
    string? Note,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CaseReviewPermissions? Permissions = null);

internal sealed record CaseReviewPermissions(
    bool UpdateDetails, bool CorrectRegistration, bool ConfirmReview, bool ResolveDuplicate, bool ManageDocumentRequests);

internal sealed record DuplicateCandidateResponse(
    Guid CaseId,
    string State,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AccidentOccurredAt,
    IReadOnlyList<string> MatchedOn);

internal sealed record DuplicateCandidateListResponse(IReadOnlyList<DuplicateCandidateResponse> Items);
