using System.Buffers.Binary;
using System.Buffers.Text;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Case.Api;

/// <summary>
/// The queries carry no tenant condition of their own: <see cref="CaseDbContext"/> applies it to
/// all of them, so a case of another tenant is indistinguishable from one that does not exist.
/// A change, its history, its audit record and its outbox event (and, for a creation, the
/// idempotency receipt) are committed together or not at all.
/// Contract: wwwroot/openapi/cases.json in the host.
/// </summary>
internal static class CaseEndpoints
{
    internal const int ListLimit = 100;
    internal const string IdempotencyKeyHeader = "Idempotency-Key";
    internal const string ReplayedHeader = "Idempotency-Replayed";

    private const string CreateOperation = "Case.CreateDraft";
    private const string UpdateOperation = "Case.UpdateDraft";
    private const int ContractVersion = 1;
    private const string CreationScope = "case:new";
    private const string RegisterOperation = "Case.Register";
    private const string Draft = "Draft";
    private const string Open = "Open";
    private const string ResourceKind = "Case";

    internal static void Map(RouteGroupBuilder cases)
    {
        cases.MapGet("", ListAsync)
            .WithName("ListCases")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapPost("", CreateAsync)
            .WithName("CreateDraftCase")
            .RequirePermission(TenantOperations.CreateDraftCase);
        cases.MapGet("{caseId:guid}", GetAsync)
            .WithName("GetCase")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapPut("{caseId:guid}/accident-facts", UpdateAccidentFactsAsync)
            .WithName("UpdateCaseAccidentFacts")
            .RequirePermission(TenantOperations.UpdateDraftCase);
        // Registering ends the draft, so it needs the right to change a draft and nothing new.
        cases.MapPost("{caseId:guid}/register", RegisterAsync)
            .WithName("RegisterCase")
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
        Guid caseId, HttpContext http, CaseDbContext database, CancellationToken cancellationToken)
    {
        CaseRecord? record = await database.CaseRecords.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (record is null)
        {
            return Unavailable();
        }

        SetETag(http, VersionOf(record));
        return Results.Ok(ToResponse(record));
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

        await using (IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken))
        {
            database.CaseRecords.Add(record);
            database.CaseHistory.Add(History(record, "DraftCreated", before: null, actor, now));
            await database.SaveChangesAsync(cancellationToken);

            DbTransaction shared = transaction.GetDbTransaction();
            await RecordEffectAsync(
                shared, record, CreateOperation, "Case.DraftCreated", actor, audit, ledger, cancellationToken);
            IdempotencyReceipt receipt = new(fingerprint, ResourceKind, record.CaseId, VersionOf(record));
            if (await ledger.TryRecordReceiptAsync(shared, scope, receipt, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return Created(http, ToResponse(record), VersionOf(record));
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

        http.Response.Headers[ReplayedHeader] = "true";
        return Created(
            http,
            new CaseResponse(
                receipt.EffectId, Draft, createdAt.Value, request.AccidentKind, request.LossKind,
                request.AccidentOccurredAt?.ToUniversalTime(), request.ManualAddress),
            receipt.EffectVersion);
    }

    /// <summary>Needs If-Match with the ETag the caller read: 428 without it, 412 if it is out of date.</summary>
    private static async Task<IResult> UpdateAccidentFactsAsync(
        Guid caseId,
        AccidentFactsRequest request,
        HttpContext http,
        CaseDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = Validate(request);
        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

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

        // Exactly the one current strong tag; a wildcard, a weak tag or a list does not match.
        if (ifMatch.Count != 1 || !string.Equals(ifMatch[0], Quoted(VersionOf(record)), StringComparison.Ordinal))
        {
            return Stale();
        }

        if (record.State != Draft)
        {
            return new ApiProblem(StatusCodes.Status409Conflict, "case_not_draft");
        }

        TenantContext actor = Required(tenant);
        DateTimeOffset now = clock.GetUtcNow();
        string before = Facts(record);
        Apply(record, request);
        // Every accepted change makes a new version, also one that repeats the same values.
        database.Entry(record).Property(x => x.State).IsModified = true;
        database.CaseHistory.Add(History(record, "AccidentFactsUpdated", before, actor, now));

        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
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
            transaction.GetDbTransaction(), record, UpdateOperation, "Case.DraftUpdated", actor, audit, ledger,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        SetETag(http, VersionOf(record));
        return Results.Ok(ToResponse(record));
    }

    /// <summary>
    /// Registers a draft: Draft becomes Open once the accident facts that exist today are complete.
    /// The registrant's phone and the vehicles of FR-003 are not modelled yet, so this is a first
    /// step of registration, not all of it. Needs If-Match like every change.
    /// </summary>
    private static async Task<IResult> RegisterAsync(
        Guid caseId,
        HttpContext http,
        CaseDbContext database,
        ICurrentTenant tenant,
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
        Dictionary<string, string[]> missing = RegistrationGaps(record, now);
        if (missing.Count > 0)
        {
            return ApiProblem.InvalidFields(missing);
        }

        TenantContext actor = Required(tenant);
        string facts = Facts(record);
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
        return Results.Ok(ToResponse(record));
    }

    /// <summary>The fields registration needs, named like the request fields; the time is checked by the server's clock.</summary>
    private static Dictionary<string, string[]> RegistrationGaps(CaseRecord record, DateTimeOffset now)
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

        if (string.IsNullOrWhiteSpace(record.ManualAddress))
        {
            errors["manualAddress"] = ["Required to register."];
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
        CaseRecord record, string changeKind, string? before, TenantContext actor, DateTimeOffset now) => new()
        {
            OwnerTenantId = record.OwnerTenantId,
            CaseId = record.CaseId,
            ChangeId = Guid.NewGuid(),
            ChangeKind = changeKind,
            BeforeState = before is null ? null : record.State,
            AfterState = record.State,
            BeforeAfterFacts = $$"""{"before":{{before ?? "null"}},"after":{{Facts(record)}}}""",
            ActorAccountId = actor.AccountId,
            ActingOrganizationId = actor.OrganizationId,
            OccurredAt = now,
        };

    private static string Facts(CaseRecord record) => JsonSerializer.Serialize(new
    {
        record.AccidentKind,
        record.LossKind,
        record.AccidentOccurredAt,
        record.ManualAddress,
    });

    private static void Apply(CaseRecord record, AccidentFactsRequest request)
    {
        record.AccidentKind = request.AccidentKind;
        record.LossKind = request.LossKind;
        record.AccidentOccurredAt = request.AccidentOccurredAt?.ToUniversalTime();
        record.ManualAddress = request.ManualAddress;
    }

    /// <summary>Of the content that has an effect: the same instant written with another offset is equal.</summary>
    private static byte[] Fingerprint(AccidentFactsRequest request) => SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new[]
        {
            request.AccidentKind,
            request.LossKind,
            request.AccidentOccurredAt?.ToUniversalTime().ToString("O"),
            request.ManualAddress,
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

        if (request.ManualAddress is { Length: > 1000 })
        {
            errors["manualAddress"] = ["Must be at most 1000 characters."];
        }

        return errors;
    }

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

/// <summary>The accident facts of a draft, all optional. It has no tenant or owner field by design.</summary>
internal sealed record AccidentFactsRequest(
    string? AccidentKind,
    string? LossKind,
    DateTimeOffset? AccidentOccurredAt,
    string? ManualAddress);
