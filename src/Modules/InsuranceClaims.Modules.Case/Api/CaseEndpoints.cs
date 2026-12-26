using System.Buffers.Binary;
using System.Buffers.Text;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Case.Api;

/// <summary>
/// The queries carry no tenant condition of their own: <see cref="CaseDbContext"/> applies it to
/// all of them, so a case of another tenant is indistinguishable from one that does not exist.
/// A change, its history, its audit record and its outbox event (and, for a creation, the
/// idempotency receipt) are committed together or not at all.
/// Contract: wwwroot/openapi/cases.json in the host.
/// </summary>
internal static partial class CaseEndpoints
{
    internal const int ListLimit = 100;
    internal const int MaxVehicles = 2;
    private const string TwoVehicleAccident = "TwoVehicle";
    internal const string IdempotencyKeyHeader = "Idempotency-Key";
    internal const string ReplayedHeader = "Idempotency-Replayed";

    private const string CreateOperation = "Case.CreateDraft";
    private const string UpdateOperation = "Case.UpdateDraft";
    private const string CorrectRegistrationOperation = "Case.CorrectRegistration";
    private const int ContractVersion = 1;
    private const string CreationScope = "case:new";
    private const string RegisterOperation = "Case.Register";
    private const string DraftCreated = "DraftCreated";
    private const string Draft = "Draft";
    private const string Open = "Open";
    private const string ResourceKind = "Case";

    internal static void Map(RouteGroupBuilder cases)
    {
        cases.MapPost("{caseId:guid}/parties/{partyId:guid}/representations/{requestId:guid}", ReviewRepresentationAsync)
            .WithName("ReviewRepresentation").RequirePermission(TenantOperations.ManagePersonalCaseGrants);
        cases.MapGet("registration-options", BrokerageOptionsAsync).WithName("GetCaseRegistrationOptions")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapGet("", ListAsync)
            .WithName("ListCases")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapGet("summary", SummaryAsync)
            .WithName("CaseSummary")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapPost("", CreateAsync)
            .WithName("CreateDraftCase")
            .RequirePermission(TenantOperations.CreateDraftCase);
        cases.MapGet("{caseId:guid}", GetAsync)
            .WithName("GetCase")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapGet("{caseId:guid}/history", GetHistoryAsync)
            .WithName("GetCaseHistory")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapPut("{caseId:guid}/accident-facts", UpdateAccidentFactsAsync)
            .WithName("UpdateCaseAccidentFacts")
            .RequirePermission(TenantOperations.UpdateDraftCase);
        cases.MapPut("{caseId:guid}/registration-facts", CorrectRegistrationFactsAsync)
            .WithName("CorrectCaseRegistration")
            .RequirePermission(TenantOperations.CorrectCaseRegistration);
        // Registering ends the draft, so it needs the right to change a draft and nothing new.
        cases.MapPost("{caseId:guid}/register", RegisterAsync)
            .WithName("RegisterCase")
            .RequirePermission(TenantOperations.UpdateDraftCase);
        cases.MapPost("{caseId:guid}/reopen", ReopenAsync)
            .WithName("ReopenCase")
            .RequirePermission(TenantOperations.ReopenCases);
        cases.MapPost("{caseId:guid}/close", CloseAsync)
            .WithName("CloseCase")
            .RequirePermission(TenantOperations.CloseCases);
        cases.MapGet("{caseId:guid}/closure-readiness", GetClosureReadinessAsync)
            .WithName("GetCaseClosureReadiness")
            .RequirePermission(TenantOperations.ReadCase)
            .RequirePermission(TenantOperations.ReadClaimFinancials);
        cases.MapGet("{caseId:guid}/closure-history", GetClosureHistoryAsync)
            .WithName("GetCaseClosureHistory")
            .RequirePermission(TenantOperations.ReadCase)
            .RequirePermission(TenantOperations.ReadClaimFinancials);
        MapDetails(cases);
        MapReview(cases);
        MapAddressLookup(cases);
          MapPersonalGrants(cases);
    }

    private static async Task<IResult> ListAsync(
        string? state, string? reviewReadiness, string? reference, string? createdFrom, string? createdBefore,
        int? offset, int? limit,
        CaseDbContext database, CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = ValidateFilters(state, reviewReadiness);
        CaseSearchFilter search = ValidateSearch(reference, createdFrom, createdBefore, errors);
        ValidatePage(offset, limit, errors);
        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        int start = offset ?? 0;
        int size = limit ?? ListLimit;
        // Tenant and queue filters apply before paging. Fetch one extra row to detect the next page.
        IQueryable<CaseRecord> matching = search.Apply(Filtered(database, state, reviewReadiness));
        List<CaseRecord> records = await matching
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.CaseId)
            .Skip(start)
            .Take(size + 1)
            .ToListAsync(cancellationToken);
        int? nextOffset = RemoveExtraItem(records, start, size);
        // The last page already shows how many there are; any other page asks, with the same filters.
        int total = nextOffset is null && (records.Count > 0 || start == 0)
            ? start + records.Count
            : await matching.CountAsync(cancellationToken);

        Guid[] ids = [.. records.Select(x => x.CaseId)];
        List<CaseVehicle> vehicles = await database.CaseVehicles.AsNoTracking()
            .Where(x => ids.Contains(x.CaseId))
            .ToListAsync(cancellationToken);
        ILookup<Guid, CaseVehicle> byCase = vehicles.ToLookup(x => x.CaseId);

        HashSet<Guid> ready = [.. await database.CaseReviews.AsNoTracking()
            .Where(x => ids.Contains(x.CaseId)).Select(x => x.CaseId).ToListAsync(cancellationToken)];
        Dictionary<Guid, Guid> originals = await database.CaseDuplicates.AsNoTracking()
            .Where(x => ids.Contains(x.CaseId))
            .ToDictionaryAsync(x => x.CaseId, x => x.OriginalCaseId, cancellationToken);

        return Results.Ok(new CaseListResponse([.. records.Select(x => ToResponse(x, byCase[x.CaseId]) with
        {
            ReviewReadiness = ready.Contains(x.CaseId) ? Ready : NotConfirmed,
            Point = null,
            DuplicateOfCaseId = originals.TryGetValue(x.CaseId, out Guid original) ? original : null,
        })], nextOffset, total));
    }

    /// <summary>Counts of the tenant's cases by state, from the database at this moment. Nothing is cached or estimated.</summary>
    private static async Task<IResult> SummaryAsync(string? state, string? reviewReadiness, string? reference,
        string? createdFrom, string? createdBefore, CaseDbContext database, CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = ValidateFilters(state, reviewReadiness);
        CaseSearchFilter search = ValidateSearch(reference, createdFrom, createdBefore, errors);
        if (errors.Count != 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        Dictionary<string, int> counts = await search.Apply(Filtered(database, state, reviewReadiness))
            .GroupBy(x => x.State)
            .Select(group => new { State = group.Key, Count = group.Count() })
            .ToDictionaryAsync(x => x.State, x => x.Count, cancellationToken);

        return Results.Ok(new CaseSummaryResponse(
            counts.Values.Sum(),
            [.. States.Select(code => new StateCount(code, counts.GetValueOrDefault(code)))]));
    }

    internal static CaseSearchFilter ValidateSearch(string? reference, string? createdFrom, string? createdBefore,
        Dictionary<string, string[]> errors)
    {
        Guid? caseId = null;
        if (reference is not null)
        {
            if (Guid.TryParseExact(reference, "D", out Guid parsed) && parsed != Guid.Empty)
            {
                caseId = parsed;
            }
            else
            {
                errors["reference"] = ["Must be the exact case identifier."];
            }
        }

        DateTimeOffset? from = DateBoundary(createdFrom, nameof(createdFrom), errors);
        DateTimeOffset? before = DateBoundary(createdBefore, nameof(createdBefore), errors);
        if (from >= before)
        {
            errors["createdBefore"] = ["Must be after createdFrom."];
        }
        return new(caseId, from, before);
    }

    private static DateTimeOffset? DateBoundary(string? input, string field, Dictionary<string, string[]> errors)
    {
        if (input is null)
        {
            return null;
        }
        if (IranCalendar.TryReadStartOfDay(input, out DateTimeOffset start))
        {
            return start;
        }
        errors[field] = ["Must be a calendar date in Iran in YYYY-MM-DD format."];
        return null;
    }

    private static async Task<IResult> GetAsync(
        Guid caseId, HttpContext http, CaseDbContext database, CancellationToken cancellationToken)
    {
        CaseRecord? record = await database.CaseRecords.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (record is null)
        {
            return Unavailable();
        }

        SetETag(http, VersionOf(record));
        return Results.Ok(await FullResponseAsync(database, record, cancellationToken));
    }

    private static async Task<IResult> GetHistoryAsync(Guid caseId, int? offset, int? limit, HttpContext http,
        CaseDbContext database, CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = [];
        ValidatePage(offset, limit, errors);
        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        if (!await database.CaseRecords.AnyAsync(x => x.CaseId == caseId, cancellationToken))
        {
            return Unavailable();
        }

        int start = offset ?? 0;
        int size = limit ?? ListLimit;
        List<CaseHistoryItem> items = await database.CaseHistory.AsNoTracking().Where(x => x.CaseId == caseId)
            .OrderByDescending(x => x.OccurredAt).ThenBy(x => x.ChangeId).Skip(start).Take(size + 1)
            .Select(x => new CaseHistoryItem(x.ChangeId, x.ChangeKind, x.BeforeState, x.AfterState, x.OccurredAt, x.ActorAccountId))
            .ToListAsync(cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new CaseHistoryResponse(items, RemoveExtraItem(items, start, size)));
    }

    private static void ValidatePage(int? offset, int? limit, Dictionary<string, string[]> errors)
    {
        if (offset is < 0)
        {
            errors["offset"] = ["Must be zero or greater."];
        }

        if (limit is < 1 or > ListLimit)
        {
            errors["limit"] = [$"Must be between 1 and {ListLimit}."];
        }
    }

    private static int? RemoveExtraItem<T>(List<T> items, int offset, int limit)
    {
        if (items.Count <= limit)
        {
            return null;
        }

        items.RemoveAt(limit);
        return offset <= int.MaxValue - limit ? offset + limit : null;
    }

    /// <summary>The case with what was decided about it: review readiness and the original of a duplicate.</summary>
    private static async Task<CaseResponse> FullResponseAsync(
        CaseDbContext database, CaseRecord record, CancellationToken cancellationToken) =>
        ToResponse(record, await VehiclesOfAsync(database, record.CaseId, cancellationToken)) with
        {
            ReviewReadiness = await database.CaseReviews.AnyAsync(x => x.CaseId == record.CaseId, cancellationToken)
                ? Ready
                : NotConfirmed,
            DuplicateOfCaseId = await database.CaseDuplicates.AsNoTracking()
                .Where(x => x.CaseId == record.CaseId)
                .Select(x => (Guid?)x.OriginalCaseId)
                .SingleOrDefaultAsync(cancellationToken),
        };

    private static async Task<List<CaseVehicle>> VehiclesOfAsync(
        CaseDbContext database, Guid caseId, CancellationToken cancellationToken) =>
        await database.CaseVehicles.AsNoTracking()
            .Where(x => x.CaseId == caseId)
            .OrderBy(x => x.Position)
            .ToListAsync(cancellationToken);

    private static List<CaseVehicle> NewVehicles(CaseRecord record, AccidentFactsRequest request) =>
    [
        .. (request.Vehicles ?? []).Select((vehicle, index) => new CaseVehicle
        {
            OwnerTenantId = record.OwnerTenantId,
            CaseId = record.CaseId,
            VehicleId = Guid.NewGuid(),
            Position = index + 1,
            VehicleModel = vehicle.VehicleModel!.Trim(),
        }),
    ];

    /// <summary>
    /// The vehicles an update asks for, or null when it names one the case does not have, or one twice. A vehicle
    /// named by its id is the same one at any place and with any model. A caller that names no ids says nothing about
    /// identity, so only an unchanged model at an unchanged place is the same vehicle; everything else is a new one.
    /// </summary>
    private static List<CaseVehicle>? ArrangeVehicles(
        CaseRecord record, AccidentFactsRequest request, IReadOnlyList<CaseVehicle> stored)
    {
        List<CaseVehicle> arranged = NewVehicles(record, request);
        Guid?[] named = [.. (request.Vehicles ?? []).Select(x => x.VehicleId)];
        Guid[] ids = [.. named.OfType<Guid>()];
        if (ids.Distinct().Count() != ids.Length || ids.Except(stored.Select(x => x.VehicleId)).Any())
        {
            return null;
        }

        for (int index = 0; index < arranged.Count; index++)
        {
            CaseVehicle wanted = arranged[index];
            if (stored.FirstOrDefault(x => ids.Length > 0
                ? x.VehicleId == named[index]
                : x.Position == wanted.Position && x.VehicleModel == wanted.VehicleModel) is { } same)
            {
                same.Position = wanted.Position;
                same.VehicleModel = wanted.VehicleModel;
                arranged[index] = same;
            }
        }

        return arranged;
    }

    /// <summary>
    /// Creates a draft in the tenant of the session. Repeating the request with the same
    /// Idempotency-Key returns what the first one returned and creates nothing.
    /// </summary>
    private static async Task<IResult> CreateAsync(
        AccidentFactsRequest request,
        HttpContext http,
        CaseDbContext database,
        ICurrentTenant tenant,
        IBrokerageActivity brokerage,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (http.Request.Headers[IdempotencyKeyHeader] is not [{ } key])
        {
            return new ApiProblem(StatusCodes.Status400BadRequest, "idempotency_key_required");
        }

        Dictionary<string, string[]> errors = Validate(request);
        if (request.Point != null) errors["point"] = ["Select a point after saving the draft."];
        if (NamesVehicleIds(request)) errors["vehicles"] = ["A new case gives its vehicles their ids."];
        if (!IsWellFormedKey(key))
        {
            errors[IdempotencyKeyHeader] = ["Must be 8 to 128 ASCII letters, digits, hyphens or underscores."];
        }

        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        TenantContext actor = Required(tenant);
        IdempotencyScope scope = new(CreateOperation, ContractVersion, actor, CreationScope, key);
        byte[] fingerprint = Fingerprint(request);

        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } stored)
        {
            return await ReplayAsync(stored, fingerprint, request, http, database, cancellationToken);
        }

        DateTimeOffset now = clock.GetUtcNow();
        CaseRecord record = new()
        {
            OwnerTenantId = actor.TenantId,
            CaseId = Guid.NewGuid(),
            // The brokerage's own staff route; the public and insurer routes are not built.
            RegistrationRoute = "Dedicated",
            RegisteringAccountId = actor.AccountId,
            RegisteringOrganizationId = actor.OrganizationId,
            State = Draft,
            CreatedAt = now,
        };
        Apply(record, request);
        List<CaseVehicle> vehicles = NewVehicles(record, request);

        await using (IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken))
        {
            DbTransaction shared = transaction.GetDbTransaction();
            if (!await brokerage.LockActiveAsync(actor.TenantId, shared, cancellationToken))
            {
                return new ApiProblem(StatusCodes.Status403Forbidden, "tenant_context_unavailable");
            }

            database.CaseRecords.Add(record);
            database.CaseVehicles.AddRange(vehicles);
            database.CaseHistory.Add(History(record, DraftCreated, before: null, vehicles, actor, now));
            await database.SaveChangesAsync(cancellationToken);

            await RecordEffectAsync(
                shared, record, CreateOperation, "Case.DraftCreated", actor, audit, ledger, cancellationToken);
            IdempotencyReceipt receipt = new(fingerprint, ResourceKind, record.CaseId, VersionOf(record));
            if (await ledger.TryRecordReceiptAsync(shared, scope, receipt, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return Created(http, ToResponse(record, vehicles), VersionOf(record));
            }

            // A concurrent request with the same key committed first: undo all of this one.
            await transaction.RollbackAsync(cancellationToken);
        }

        database.ChangeTracker.Clear();
        return await ledger.FindReceiptAsync(scope, cancellationToken) is { } winner
            ? await ReplayAsync(winner, fingerprint, request, http, database, cancellationToken)
            : new ApiProblem(StatusCodes.Status409Conflict, "operation_in_progress");
    }

    /// <summary>
    /// The answer of the original creation, even if the draft has changed since: same identifier,
    /// content and version. Different content under the same key is a conflict.
    /// </summary>
    private static async Task<IResult> ReplayAsync(
        IdempotencyReceipt receipt,
        byte[] fingerprint,
        AccidentFactsRequest request,
        HttpContext http,
        CaseDbContext database,
        CancellationToken cancellationToken)
    {
        if (!CryptographicOperations.FixedTimeEquals(receipt.Fingerprint, fingerprint))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "idempotency_conflict");
        }

        DateTimeOffset? createdAt = await database.CaseRecords.AsNoTracking()
            .Where(x => x.CaseId == receipt.EffectId)
            .Select(x => (DateTimeOffset?)x.CreatedAt)
            .SingleOrDefaultAsync(cancellationToken);
        if (createdAt is null)
        {
            return Unavailable();
        }

        Guid?[] vehicleIds = await CreatedVehicleIdsAsync(database, receipt.EffectId, cancellationToken);
        http.Response.Headers[ReplayedHeader] = "true";
        return Created(
            http,
            new CaseResponse(
                receipt.EffectId, Draft, createdAt.Value, request.AccidentKind, request.LossKind,
                request.AccidentOccurredAt?.ToUniversalTime(), request.ManualAddress, request.RegistrantMobile,
                [.. (request.Vehicles ?? []).Select((x, index) =>
                    new VehicleResponse(x.VehicleModel!.Trim(), vehicleIds.ElementAtOrDefault(index)))]),
            receipt.EffectVersion);
    }

    /// <summary>The ids the creation gave, from its own history record; none for a case made before they were recorded.</summary>
    private static async Task<Guid?[]> CreatedVehicleIdsAsync(
        CaseDbContext database, Guid caseId, CancellationToken cancellationToken)
    {
        string? facts = await database.CaseHistory.AsNoTracking()
            .Where(x => x.CaseId == caseId && x.ChangeKind == DraftCreated)
            .Select(x => x.BeforeAfterFacts)
            .FirstOrDefaultAsync(cancellationToken);
        if (facts is null)
        {
            return [];
        }

        using JsonDocument document = JsonDocument.Parse(facts);
        return document.RootElement.GetProperty("after").TryGetProperty("VehicleIds", out JsonElement ids)
            ? [.. ids.EnumerateArray().Select(x => (Guid?)x.GetGuid())]
            : [];
    }

    private static Task<IResult> UpdateAccidentFactsAsync(
        Guid caseId,
        AccidentFactsRequest request,
        HttpContext http,
        CaseDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken) =>
        ChangeAccidentFactsAsync(caseId, request, http, database, tenant, ledger, audit, clock,
            correctingRegistration: false, cancellationToken);

    private static Task<IResult> CorrectRegistrationFactsAsync(
        Guid caseId,
        AccidentFactsRequest request,
        HttpContext http,
        CaseDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken) =>
        ChangeAccidentFactsAsync(caseId, request, http, database, tenant, ledger, audit, clock,
            correctingRegistration: true, cancellationToken);

    private static async Task<IResult> ChangeAccidentFactsAsync(
        Guid caseId,
        AccidentFactsRequest request,
        HttpContext http,
        CaseDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        bool correctingRegistration,
        CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = Validate(request);
        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        CaseRecord? record = await database.CaseRecords
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (Precondition(record, http) is { } refusal)
        {
            return refusal;
        }

        string requiredState = correctingRegistration ? Open : Draft;
        if (record!.State != requiredState)
        {
            return new ApiProblem(StatusCodes.Status409Conflict,
                correctingRegistration ? "case_not_open" : "case_not_draft");
        }

        if (request.Point is { } point && (point.Latitude != record.Latitude || point.Longitude != record.Longitude)
            && (correctingRegistration || await http.RequestServices.GetRequiredService<ICaseAddressLookup>()
                .FrameAsync(cancellationToken) == null))
            return new ApiProblem(503, "address_lookup_not_configured");

        // Review confirmation also changes the case rowversion, so a concurrent confirmation makes this write stale.
        if (correctingRegistration && await database.CaseReviews.AnyAsync(x => x.CaseId == caseId, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "registration_already_reviewed");
        }

        DateTimeOffset now = clock.GetUtcNow();
        List<CaseVehicle> oldVehicles = await database.CaseVehicles
            .Where(x => x.CaseId == caseId).OrderBy(x => x.Position).ToListAsync(cancellationToken);
        // A party names its vehicle by place, so the vehicle that stands there now is read before any place changes.
        List<CaseParty> linkedParties = await database.CaseParties
            .Where(x => x.CaseId == caseId && x.VehiclePosition != null).OrderBy(x => x.Position).ToListAsync(cancellationToken);
        Dictionary<Guid, Guid?> vehicleOf = linkedParties.ToDictionary(
            x => x.PartyId, x => oldVehicles.FirstOrDefault(vehicle => vehicle.Position == x.VehiclePosition)?.VehicleId);
        var previousAccident = record.AccidentKind;
        var previousLoss = record.LossKind;
        string before = Facts(record, oldVehicles, linkedParties);
        if (ArrangeVehicles(record, request, oldVehicles) is not { } vehicles)
        {
            return Invalid("vehicles", "A vehicleId must be one of this case and appear once. Leave it out for a new vehicle.");
        }

        Apply(record, request);
        if (correctingRegistration && RegistrationGaps(record, vehicles, now) is { Count: > 0 } missing)
        {
            return ApiProblem.InvalidFields(missing);
        }

        // A link follows its vehicle to the new place. Without that vehicle the person decides about the party first.
        foreach (CaseParty party in linkedParties)
        {
            if (vehicles.FirstOrDefault(x => x.VehicleId == vehicleOf[party.PartyId]) is not { } vehicle)
            {
                return new ApiProblem(StatusCodes.Status409Conflict, "party_vehicle_missing");
            }

            party.VehiclePosition = vehicle.Position;
        }

        TenantContext actor = Required(tenant);
        database.CaseVehicles.RemoveRange(oldVehicles.Except(vehicles));
        database.CaseVehicles.AddRange(vehicles.Except(oldVehicles));
        // Every accepted change makes a new version, also one that repeats the same values.
        database.Entry(record).Property(x => x.State).IsModified = true;
        string changeKind = correctingRegistration ? "CaseRegistrationCorrected" : "AccidentFactsUpdated";
        database.CaseHistory.Add(History(record, changeKind, before, vehicles, actor, now, linkedParties));

        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        // This writes parties too, so it takes the case first, as every change of the parties does. The version
        // read above still decides: a change committed meanwhile makes this one stale.
        await LockOwnedCaseAsync(database, actor.TenantId, caseId, cancellationToken);
        if (correctingRegistration && (previousAccident != record.AccidentKind || previousLoss != record.LossKind))
        {
            var options = await http.RequestServices.GetRequiredService<IRegistrationCatalog>()
                .ReadAsync(actor.TenantId, clock.GetUtcNow(), transaction.GetDbTransaction(), cancellationToken);
            if (!ValidCorrection(options, previousAccident, previousLoss, record.AccidentKind, record.LossKind))
                return new ApiProblem(409, "catalog_value_unavailable");
        }
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Changed by someone else between the read above and this write.
            return Stale();
        }

        await RecordEffectAsync(
            transaction.GetDbTransaction(), record,
            correctingRegistration ? CorrectRegistrationOperation : UpdateOperation,
            correctingRegistration ? "Case.RegistrationCorrected" : "Case.DraftUpdated",
            actor, audit, ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        SetETag(http, VersionOf(record));
        return Results.Ok(ToResponse(record, vehicles));
    }

    /// <summary>
    /// Registers a draft: Draft becomes Open once the facts FR-003 asks for are complete: accident
    /// kind, loss kind, time, address, the registrant's mobile and at least one vehicle with its model.
    /// Needs If-Match like every change.
    /// </summary>
    private static async Task<IResult> RegisterAsync(
        Guid caseId,
        IRegistrationCatalog catalog,
        HttpContext http,
        CaseDbContext database,
        ICurrentTenant tenant,
        IBrokerageActivity brokerage,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        CaseRecord? record = await database.CaseRecords
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (record is null)
        {
            return Unavailable();
        }

        var ifMatch = http.Request.Headers.IfMatch;
        if (ifMatch.Count == 0)
        {
            return new ApiProblem(StatusCodes.Status428PreconditionRequired);
        }

        if (ifMatch.Count != 1 || !string.Equals(ifMatch[0], Quoted(VersionOf(record)), StringComparison.Ordinal))
        {
            return Stale();
        }

        if (record.State != Draft)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "case_not_draft");
        }

        DateTimeOffset now = clock.GetUtcNow();
        List<CaseVehicle> vehicles = await database.CaseVehicles.AsNoTracking()
            .Where(x => x.CaseId == caseId).OrderBy(x => x.Position).ToListAsync(cancellationToken);
        Dictionary<string, string[]> missing = RegistrationGaps(record, vehicles, now);
        if (missing.Count > 0)
        {
            return ApiProblem.InvalidFields(missing);
        }

        if (await HasMissingPartyVehicleAsync(database, caseId, vehicles.Count, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "party_vehicle_missing");
        }

        TenantContext actor = Required(tenant);
        string facts = Facts(record, vehicles);
        record.State = Open;
        record.RegisteredAt = now;
        database.CaseHistory.Add(new CaseHistory
        {
            OwnerTenantId = record.OwnerTenantId,
            CaseId = record.CaseId,
            ChangeId = Guid.NewGuid(),
            ChangeKind = "CaseRegistered",
            BeforeState = Draft,
            AfterState = Open,
            BeforeAfterFacts = $$"""{"before":{{facts}},"after":{{facts}}}""",
            ActorAccountId = actor.AccountId,
            ActingOrganizationId = actor.OrganizationId,
            OccurredAt = now,
        });

        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        if (!await brokerage.LockActiveAsync(actor.TenantId, transaction.GetDbTransaction(), cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "tenant_context_unavailable");
        }
        if (!await catalog.AllowsAsync(actor.TenantId, record.AccidentKind!, record.LossKind!, now,
            transaction.GetDbTransaction(), cancellationToken))
            return new ApiProblem(409, "catalog_value_unavailable");
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }

        await RecordEffectAsync(
            transaction.GetDbTransaction(), record, RegisterOperation, "Case.Registered", actor, audit, ledger,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        SetETag(http, VersionOf(record));
        return Results.Ok(ToResponse(record, vehicles));
    }

    private static Task<bool> HasMissingPartyVehicleAsync(
        CaseDbContext database, Guid caseId, int vehicleCount, CancellationToken cancellationToken) =>
        database.CaseParties.AnyAsync(x => x.CaseId == caseId && x.VehiclePosition > vehicleCount, cancellationToken);

    /// <summary>The fields registration needs, named like the request fields; the time is checked by the server's clock.</summary>
    private static Dictionary<string, string[]> RegistrationGaps(
        CaseRecord record, IReadOnlyCollection<CaseVehicle> vehicles, DateTimeOffset now)
    {
        Dictionary<string, string[]> errors = [];
        if (string.IsNullOrEmpty(record.AccidentKind))
        {
            errors["accidentKind"] = ["Required to register."];
        }

        if (string.IsNullOrEmpty(record.LossKind))
        {
            errors["lossKind"] = ["Required to register."];
        }

        if (record.AccidentOccurredAt is not { } occurred)
        {
            errors["accidentOccurredAt"] = ["Required to register."];
        }
        else if (occurred > now)
        {
            errors["accidentOccurredAt"] = ["Must not be in the future."];
        }

        if (string.IsNullOrWhiteSpace(record.ManualAddress) && (record.Latitude == null || record.Longitude == null))
        {
            errors["manualAddress"] = ["Required to register."];
        }

        if (string.IsNullOrEmpty(record.RegistrantMobile))
        {
            errors["registrantMobile"] = ["Required to register."];
        }

        if (vehicles.Count > MaxVehicles)
        {
            errors["vehicles"] = [$"At most {MaxVehicles} vehicles."];
        }
        else if (string.Equals(record.AccidentKind, TwoVehicleAccident, StringComparison.OrdinalIgnoreCase)
            && vehicles.Count != 2)
        {
            errors["vehicles"] = ["A two-vehicle accident needs both vehicle models."];
        }
        else if (vehicles.Count == 0)
        {
            errors["vehicles"] = ["At least one vehicle with its model is required to register."];
        }

        return errors;
    }

    /// <summary>The audit record and the outbox event of a change, in the transaction of the change.</summary>
    private static async Task RecordEffectAsync(
        DbTransaction transaction,
        CaseRecord record,
        string action,
        string eventType,
        TenantContext actor,
        IAuditTrail audit,
        IOperationLedger ledger,
        CancellationToken cancellationToken)
    {
        await audit.AppendAsync(
            transaction,
            new AuditEffect(
                action, actor.AccountId, record.OwnerTenantId, actor.OrganizationId, ResourceKind, record.CaseId)
            {
                ResourceVersion = VersionOf(record),
            },
            cancellationToken);
        // The row version only ever grows, so it orders the events of one case.
        await ledger.EnqueueAsync(
            transaction,
            new OutboxMessage(
                record.OwnerTenantId, ResourceKind, record.CaseId,
                BinaryPrimitives.ReadInt64BigEndian(record.RowVersion), eventType),
            cancellationToken);
    }

    private static CaseHistory History(
        CaseRecord record,
        string changeKind,
        string? before,
        IReadOnlyCollection<CaseVehicle> vehicles,
        TenantContext actor,
        DateTimeOffset now,
        IReadOnlyCollection<CaseParty>? linkedParties = null) => new()
        {
            OwnerTenantId = record.OwnerTenantId,
            CaseId = record.CaseId,
            ChangeId = Guid.NewGuid(),
            ChangeKind = changeKind,
            BeforeState = before is null ? null : record.State,
            AfterState = record.State,
            BeforeAfterFacts = $$"""{"before":{{before ?? "null"}},"after":{{Facts(record, vehicles, linkedParties)}}}""",
            ActorAccountId = actor.AccountId,
            ActingOrganizationId = actor.OrganizationId,
            OccurredAt = now,
        };

    private static string Facts(CaseRecord record, IReadOnlyCollection<CaseVehicle> vehicles,
        IReadOnlyCollection<CaseParty>? linkedParties = null) => JsonSerializer.Serialize(new
    {
        record.AccidentKind,
        record.LossKind,
        record.AccidentOccurredAt,
        record.ManualAddress,
        record.Latitude,
        record.Longitude,
        record.RegistrantMobile,
        Vehicles = vehicles.OrderBy(x => x.Position).Select(x => x.VehicleModel),
        VehicleIds = vehicles.OrderBy(x => x.Position).Select(x => x.VehicleId),
        PartyVehicles = (linkedParties ?? []).Select(x => new { x.PartyId, x.VehiclePosition }),
    });

    private static void Apply(CaseRecord record, AccidentFactsRequest request)
    {
        record.AccidentKind = request.AccidentKind;
        record.LossKind = request.LossKind;
        record.AccidentOccurredAt = request.AccidentOccurredAt?.ToUniversalTime();
        record.ManualAddress = request.ManualAddress;
        record.Latitude = request.Point?.Latitude;
        record.Longitude = request.Point?.Longitude;
        record.RegistrantMobile = request.RegistrantMobile;
    }

    /// <summary>Of the content that has an effect: the same instant written with another offset is equal.</summary>
    private static byte[] Fingerprint(AccidentFactsRequest request) => SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new[]
        {
            request.AccidentKind,
            request.LossKind,
            request.AccidentOccurredAt?.ToUniversalTime().ToString("O"),
            request.ManualAddress,
            request.RegistrantMobile,
            string.Join('\u001f', (request.Vehicles ?? []).Select(x => x.VehicleModel!.Trim())),
        }));

    private static bool IsWellFormedKey(string key) =>
        key.Length is >= 8 and <= 128 && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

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

        if (request.Point is { } point && (!point.IsValid() || decimal.Round(point.Latitude, 6) != point.Latitude
            || decimal.Round(point.Longitude, 6) != point.Longitude))
            errors["point"] = ["Provide valid coordinates with up to six decimal places."];
        if (request.ManualAddress is { Length: > 1000 } || request.ManualAddress?.Any(c => char.IsControl(c) && c is not ('\r' or '\n')) == true)
        {
            errors["manualAddress"] = ["Must be at most 1000 characters."];
        }

        if (request.RegistrantMobile is { } mobile
            && (mobile.Length != 11 || !mobile.StartsWith("09", StringComparison.Ordinal)
                || !mobile.All(char.IsAsciiDigit)))
        {
            errors["registrantMobile"] = ["Must be an 11-digit mobile number starting with 09."];
        }

        if (request.Vehicles is { } vehicles)
        {
            if (vehicles.Count > MaxVehicles)
            {
                errors["vehicles"] = [$"At most {MaxVehicles} vehicles."];
            }
            else if (vehicles.Any(x => x is null || string.IsNullOrWhiteSpace(x.VehicleModel)
                || x.VehicleModel.Trim().Length > 100 || x.VehicleModel.Any(char.IsControl)))
            {
                errors["vehicles"] = ["Each vehicle needs a model of 1 to 100 characters."];
            }
        }

        return errors;
    }

    private static bool NamesVehicleIds(AccidentFactsRequest request) =>
        request.Vehicles?.Any(x => x?.VehicleId is not null) == true;

    private static TenantContext Required(ICurrentTenant tenant) =>
        tenant.Context ?? throw new InvalidOperationException("The endpoint ran without a tenant context.");

    private static string VersionOf(CaseRecord record) => Base64Url.EncodeToString(record.RowVersion);

    private static string Quoted(string version) => $"\"{version}\"";

    private static void SetETag(HttpContext http, string version) => http.Response.Headers.ETag = Quoted(version);

    private static IResult Created(HttpContext http, CaseResponse body, string version)
    {
        SetETag(http, version);
        return Results.Created($"/api/cases/{body.CaseId}", body);
    }

    /// <summary>The same answer for a missing case and for one the caller may not see.</summary>
    private static ApiProblem Unavailable() => new(StatusCodes.Status404NotFound);

    private static ApiProblem Stale() => new(StatusCodes.Status412PreconditionFailed);

    private static CaseResponse ToResponse(CaseRecord record, IEnumerable<CaseVehicle> vehicles) => new(
        record.CaseId,
        record.State,
        record.CreatedAt,
        record.AccidentKind,
        record.LossKind,
        record.AccidentOccurredAt,
        record.ManualAddress,
        record.RegistrantMobile,
        [.. vehicles.OrderBy(x => x.Position).Select(x => new VehicleResponse(x.VehicleModel, x.VehicleId))],
        Point: record.Latitude is decimal lat && record.Longitude is decimal lng ? new(lat, lng) : null);
}

internal sealed record StateCount(string State, int Count);

internal sealed record CaseSummaryResponse(int Total, IReadOnlyList<StateCount> ByState);

internal sealed record CaseSearchFilter(Guid? CaseId, DateTimeOffset? CreatedFrom, DateTimeOffset? CreatedBefore)
{
    internal IQueryable<CaseRecord> Apply(IQueryable<CaseRecord> query)
    {
        if (CaseId is { } id)
        {
            query = query.Where(x => x.CaseId == id);
        }
        if (CreatedFrom is { } from)
        {
            query = query.Where(x => x.CreatedAt >= from);
        }
        if (CreatedBefore is { } before)
        {
            query = query.Where(x => x.CreatedAt < before);
        }
        return query;
    }
}

/// <param name="VehicleId">The id the case gave this vehicle; left out for a new one.</param>
internal sealed record VehicleRequest(string? VehicleModel, Guid? VehicleId = null);

internal sealed record VehicleResponse(
    string VehicleModel, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? VehicleId = null);

internal sealed record CaseResponse(
    Guid CaseId,
    string State,
    DateTimeOffset CreatedAt,
    string? AccidentKind,
    string? LossKind,
    DateTimeOffset? AccidentOccurredAt,
    string? ManualAddress,
    string? RegistrantMobile,
    IReadOnlyList<VehicleResponse> Vehicles,
    string ReviewReadiness = "NotConfirmed",
    Guid? DuplicateOfCaseId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CaseMapPoint? Point = null);

/// <param name="Total">All cases of the tenant that match the filters, not only this page.</param>
internal sealed record CaseListResponse(
    IReadOnlyList<CaseResponse> Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? NextOffset,
    int Total);

internal sealed record CaseHistoryItem(Guid ChangeId, string ChangeKind, string? BeforeState, string AfterState,
    DateTimeOffset OccurredAt, Guid ActorAccountId);

internal sealed record CaseHistoryResponse(
    IReadOnlyList<CaseHistoryItem> Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? NextOffset);

/// <summary>The accident facts of a draft, all optional. It has no tenant or owner field by design.</summary>
internal sealed record AccidentFactsRequest(
    string? AccidentKind,
    string? LossKind,
    DateTimeOffset? AccidentOccurredAt,
    string? ManualAddress,
    string? RegistrantMobile = null,
    IReadOnlyList<VehicleRequest>? Vehicles = null, CaseMapPoint? Point = null);
