using System.Data.Common;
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
/// The parties and insurance policies of a case. Both are optional, replaced as a whole and versioned
/// by the case: If-Match carries the ETag of the case, and a change makes a new one.
/// Recording a policy refers nothing to an insurer and decides nothing about cover.
/// </summary>
internal static partial class CaseEndpoints
{
    internal const int MaxParties = 20;
    internal const int MaxDrivers = 2;
    private const string Driver = "Driver";

    private static readonly string[] PartyRoleCodes =
        ["Driver", "Owner", "Injured", "Pedestrian", "PropertyOwner", "Representative"];

    private static readonly string[] Sides = ["InjuredParty", "AtFaultParty"];
    private static readonly string[] Coverages = ["ThirdParty", "Body"];

    private static void MapDetails(RouteGroupBuilder cases)
    {
        cases.MapGet("{caseId:guid}/parties", GetPartiesAsync)
            .WithName("GetCaseParties")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapPut("{caseId:guid}/parties", ReplacePartiesAsync)
            .WithName("ReplaceCaseParties")
            .RequirePermission(TenantOperations.UpdateCaseDetails);
        cases.MapGet("{caseId:guid}/insurance-policies", GetPoliciesAsync)
            .WithName("GetCaseInsurancePolicies")
            .RequirePermission(TenantOperations.ReadCase);
        cases.MapPut("{caseId:guid}/insurance-policies", ReplacePoliciesAsync)
            .WithName("ReplaceCaseInsurancePolicies")
            .RequirePermission(TenantOperations.UpdateCaseDetails);
    }

    private static async Task<IResult> GetPartiesAsync(
        Guid caseId, HttpContext http, CaseDbContext database, CancellationToken cancellationToken)
    {
        CaseRecord? record = await database.CaseRecords.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (record is null)
        {
            return Unavailable();
        }

        SetETag(http, VersionOf(record));
        return Results.Ok(new PartyListResponse(await PartiesOfAsync(database, caseId, cancellationToken)));
    }

    private static async Task<IResult> GetPoliciesAsync(
        Guid caseId, HttpContext http, CaseDbContext database, CancellationToken cancellationToken)
    {
        CaseRecord? record = await database.CaseRecords.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (record is null)
        {
            return Unavailable();
        }

        SetETag(http, VersionOf(record));
        return Results.Ok(new PolicyListResponse(await PoliciesOfAsync(database, caseId, cancellationToken)));
    }

    private static async Task<IResult> ReplacePartiesAsync(
        Guid caseId,
        PartiesRequest request,
        HttpContext http,
        CaseDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = ValidateParties(request);
        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        (CaseRecord? record, IResult? refusal) = await EditableAsync(caseId, http, database, cancellationToken);
        if (record is null)
        {
            return refusal!;
        }

        PartyRequest[] wanted = [.. request.Parties!.Select(x => x!)];
        List<PartyResponse> before = await PartiesOfAsync(database, caseId, cancellationToken);
        if (wanted.Any(x => x.PartyId is { } id && before.All(party => party.PartyId != id)))
        {
            return Invalid("parties", "A partyId must be one of this case. Leave it out for a new party.");
        }

        int vehicles = await database.CaseVehicles.CountAsync(x => x.CaseId == caseId, cancellationToken);
        if (wanted.Any(x => x.VehiclePosition > vehicles))
        {
            return Invalid("parties", "vehiclePosition must name a vehicle of the case.");
        }

        List<PartyResponse> after = [.. wanted.Select(x => new PartyResponse(
            x.PartyId ?? Guid.NewGuid(), x.FullName?.Trim(), x.Mobile, x.Side, x.Roles!, x.VehiclePosition))];

        // The set is replaced; the roles of a removed party go with it.
        database.CasePartyRoles.RemoveRange(
            await database.CasePartyRoles.Where(x => x.CaseId == caseId).ToListAsync(cancellationToken));
        database.CaseParties.RemoveRange(
            await database.CaseParties.Where(x => x.CaseId == caseId).ToListAsync(cancellationToken));

        void Add()
        {
            database.CaseParties.AddRange(after.Select((x, index) => new CaseParty
            {
                OwnerTenantId = record.OwnerTenantId,
                CaseId = record.CaseId,
                PartyId = x.PartyId,
                Position = index + 1,
                FullName = x.FullName,
                Mobile = x.Mobile,
                Side = x.Side,
                VehiclePosition = x.VehiclePosition,
            }));
            database.CasePartyRoles.AddRange(after.SelectMany(x => x.Roles.Select(role => new CasePartyRole
            {
                OwnerTenantId = record.OwnerTenantId,
                CaseId = record.CaseId,
                PartyId = x.PartyId,
                Role = role,
            })));
        }

        TenantContext actor = Required(tenant);
        return await CommitDetailsAsync(
            record, "PartiesReplaced", "Case.ReplaceParties", "Case.PartiesReplaced",
            JsonSerializer.Serialize(before), JsonSerializer.Serialize(after), Add, new PartyListResponse(after),
            http, database, actor, ledger, audit, clock, cancellationToken,
            transaction => RevokeChangedPartyGrantsAsync(database, record, before, after, actor, transaction,
                audit, clock, cancellationToken));
    }

    private static async Task<IResult> ReplacePoliciesAsync(
        Guid caseId,
        PoliciesRequest request,
        HttpContext http,
        CaseDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = ValidatePolicies(request);
        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        (CaseRecord? record, IResult? refusal) = await EditableAsync(caseId, http, database, cancellationToken);
        if (record is null)
        {
            return refusal!;
        }

        List<PolicyResponse> before = await PoliciesOfAsync(database, caseId, cancellationToken);
        List<PolicyResponse> after = Ordered(request.Policies!.Select(x => new PolicyResponse(
            x!.Side!, x.Coverage!, x.InsurerName?.Trim(), x.PolicyNumber?.Trim(), x.ValidFrom, x.ValidTo)));
        database.CaseInsurancePolicies.RemoveRange(
            await database.CaseInsurancePolicies.Where(x => x.CaseId == caseId).ToListAsync(cancellationToken));

        void Add() => database.CaseInsurancePolicies.AddRange(after.Select(x => new CaseInsurancePolicy
        {
            OwnerTenantId = record.OwnerTenantId,
            CaseId = record.CaseId,
            Side = x.Side,
            Coverage = x.Coverage,
            InsurerName = x.InsurerName,
            PolicyNumber = x.PolicyNumber,
            ValidFrom = x.ValidFrom,
            ValidTo = x.ValidTo,
        }));

        return await CommitDetailsAsync(
            record, "InsurancePoliciesReplaced", "Case.ReplaceInsurancePolicies", "Case.InsurancePoliciesReplaced",
            JsonSerializer.Serialize(before), JsonSerializer.Serialize(after), Add, new PolicyListResponse(after),
            http, database, Required(tenant), ledger, audit, clock, cancellationToken);
    }

    /// <summary>The case, if it exists, the caller holds its current version and it can still change.</summary>
    private static async Task<(CaseRecord? Record, IResult? Refusal)> EditableAsync(
        Guid caseId, HttpContext http, CaseDbContext database, CancellationToken cancellationToken)
    {
        CaseRecord? record = await database.CaseRecords
            .SingleOrDefaultAsync(x => x.CaseId == caseId, cancellationToken);
        if (record is null)
        {
            return (null, Unavailable());
        }

        var ifMatch = http.Request.Headers.IfMatch;
        if (ifMatch.Count == 0)
        {
            return (null, new ApiProblem(StatusCodes.Status428PreconditionRequired));
        }

        if (ifMatch.Count != 1 || !string.Equals(ifMatch[0], Quoted(VersionOf(record)), StringComparison.Ordinal))
        {
            return (null, Stale());
        }

        return record.State is Draft or Open
            ? (record, null)
            : (null, new ApiProblem(StatusCodes.Status409Conflict, "case_not_editable"));
    }

    /// <summary>
    /// The removal, the new rows, the history, the audit record and the outbox event in one
    /// transaction. The case row is written first: it refuses a concurrent change.
    /// </summary>
    private static async Task<IResult> CommitDetailsAsync<TBody>(
        CaseRecord record,
        string changeKind,
        string action,
        string eventType,
        string before,
        string after,
        Action add,
        TBody body,
        HttpContext http,
        CaseDbContext database,
        TenantContext actor,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken,
        Func<DbTransaction, Task>? afterRemoval = null)
    {
        // Every accepted change makes a new version, also one that repeats the same values.
        database.Entry(record).Property(x => x.State).IsModified = true;
        database.CaseHistory.Add(new CaseHistory
        {
            OwnerTenantId = record.OwnerTenantId,
            CaseId = record.CaseId,
            ChangeId = Guid.NewGuid(),
            ChangeKind = changeKind,
            BeforeState = record.State,
            AfterState = record.State,
            BeforeAfterFacts = $$"""{"before":{{before}},"after":{{after}}}""",
            ActorAccountId = actor.AccountId,
            ActingOrganizationId = actor.OrganizationId,
            OccurredAt = clock.GetUtcNow(),
        });

        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // The old rows go first, so that new ones may reuse their keys.
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }

        if (afterRemoval is not null)
        {
            await afterRemoval(transaction.GetDbTransaction());
        }
        add();
        await database.SaveChangesAsync(cancellationToken);
        await RecordEffectAsync(
            transaction.GetDbTransaction(), record, action, eventType, actor, audit, ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        SetETag(http, VersionOf(record));
        return Results.Ok(body);
    }

    private static async Task<List<PartyResponse>> PartiesOfAsync(
        CaseDbContext database, Guid caseId, CancellationToken cancellationToken)
    {
        List<CaseParty> parties = await database.CaseParties.AsNoTracking()
            .Where(x => x.CaseId == caseId).OrderBy(x => x.Position).ToListAsync(cancellationToken);
        ILookup<Guid, string> roles = (await database.CasePartyRoles.AsNoTracking()
            .Where(x => x.CaseId == caseId).ToListAsync(cancellationToken))
            .ToLookup(x => x.PartyId, x => x.Role);
        return
        [
            .. parties.Select(x => new PartyResponse(
                x.PartyId, x.FullName, x.Mobile, x.Side,
                [.. roles[x.PartyId].OrderBy(role => Array.IndexOf(PartyRoleCodes, role))], x.VehiclePosition)),
        ];
    }

    private static async Task<List<PolicyResponse>> PoliciesOfAsync(
        CaseDbContext database, Guid caseId, CancellationToken cancellationToken) =>
        Ordered((await database.CaseInsurancePolicies.AsNoTracking()
            .Where(x => x.CaseId == caseId).ToListAsync(cancellationToken))
            .Select(x => new PolicyResponse(
                x.Side, x.Coverage, x.InsurerName, x.PolicyNumber, x.ValidFrom, x.ValidTo)));

    private static List<PolicyResponse> Ordered(IEnumerable<PolicyResponse> policies) =>
    [
        .. policies.OrderBy(x => Array.IndexOf(Sides, x.Side)).ThenBy(x => Array.IndexOf(Coverages, x.Coverage)),
    ];

    /// <summary>What can be judged from the request alone. Messages never repeat what was sent.</summary>
    internal static Dictionary<string, string[]> ValidateParties(PartiesRequest request)
    {
        Dictionary<string, string[]> errors = [];
        if (request.Parties is not { } parties)
        {
            errors["parties"] = ["Required."];
        }
        else if (parties.Count > MaxParties)
        {
            errors["parties"] = [$"At most {MaxParties} parties."];
        }
        else if (parties.Any(x => x is null))
        {
            errors["parties"] = ["A party must not be null."];
        }
        else if (parties.Any(x => x!.Roles is not { Count: > 0 } roles
            || roles.Any(role => !PartyRoleCodes.Contains(role, StringComparer.Ordinal))
            || roles.Distinct(StringComparer.Ordinal).Count() != roles.Count))
        {
            errors["parties"] = ["Each party needs one or more different known roles."];
        }
        else if (parties.Any(x => !IsOptionalText(x!.FullName, 200)))
        {
            errors["parties"] = ["fullName must be 1 to 200 characters when present."];
        }
        else if (parties.Any(x => x!.Mobile is { } mobile && !IsMobile(mobile)))
        {
            errors["parties"] = ["mobile must be an 11-digit mobile number starting with 09."];
        }
        else if (parties.Any(x => x!.Side is { } side && !Sides.Contains(side, StringComparer.Ordinal)))
        {
            errors["parties"] = ["side must be InjuredParty or AtFaultParty."];
        }
        else if (parties.Any(x => x!.VehiclePosition is < 1 or > MaxVehicles))
        {
            errors["parties"] = [$"vehiclePosition must be 1 to {MaxVehicles}."];
        }
        else if (parties.Where(x => x!.PartyId is not null).GroupBy(x => x!.PartyId).Any(x => x.Count() > 1))
        {
            errors["parties"] = ["A partyId may appear once."];
        }
        else
        {
            PartyRequest?[] drivers = [.. parties.Where(x => x!.Roles!.Contains(Driver))];
            if (drivers.Length > MaxDrivers)
            {
                errors["parties"] = [$"At most {MaxDrivers} drivers."];
            }
            else if (drivers.Where(x => x!.VehiclePosition is not null)
                .GroupBy(x => x!.VehiclePosition).Any(x => x.Count() > 1))
            {
                errors["parties"] = ["A vehicle has one driver."];
            }
        }

        return errors;
    }

    internal static Dictionary<string, string[]> ValidatePolicies(PoliciesRequest request)
    {
        Dictionary<string, string[]> errors = [];
        if (request.Policies is not { } policies)
        {
            errors["policies"] = ["Required."];
        }
        else if (policies.Count > Sides.Length * Coverages.Length)
        {
            errors["policies"] = ["At most four policies."];
        }
        else if (policies.Any(x => x is null
            || !Sides.Contains(x.Side, StringComparer.Ordinal)
            || !Coverages.Contains(x.Coverage, StringComparer.Ordinal)))
        {
            errors["policies"] = ["Each policy needs a known side and coverage."];
        }
        else if (policies.GroupBy(x => (x!.Side, x.Coverage)).Any(x => x.Count() > 1))
        {
            errors["policies"] = ["At most one policy for a side and coverage."];
        }
        else if (policies.Any(x => !IsOptionalText(x!.InsurerName, 200) || !IsOptionalText(x.PolicyNumber, 100)))
        {
            errors["policies"] = ["insurerName (200) and policyNumber (100) must not be empty or longer when present."];
        }

        return errors;
    }

    private static bool IsOptionalText(string? value, int maximum) =>
        value is null
        || (!string.IsNullOrWhiteSpace(value) && value.Trim().Length <= maximum && !value.Any(char.IsControl));

    private static bool IsMobile(string value) =>
        value.Length == 11 && value.StartsWith("09", StringComparison.Ordinal) && value.All(char.IsAsciiDigit);

    private static ApiProblem Invalid(string field, string rule) =>
        ApiProblem.InvalidFields(new Dictionary<string, string[]> { [field] = [rule] });
}

internal sealed record PartyRequest(
    Guid? PartyId,
    string? FullName,
    string? Mobile,
    string? Side,
    IReadOnlyList<string>? Roles,
    int? VehiclePosition);

internal sealed record PartiesRequest(IReadOnlyList<PartyRequest?>? Parties);

internal sealed record PartyResponse(
    Guid PartyId,
    string? FullName,
    string? Mobile,
    string? Side,
    IReadOnlyList<string> Roles,
    int? VehiclePosition);

internal sealed record PartyListResponse(IReadOnlyList<PartyResponse> Parties);

internal sealed record PolicyRequest(
    string? Side,
    string? Coverage,
    string? InsurerName,
    string? PolicyNumber,
    DateOnly? ValidFrom,
    DateOnly? ValidTo);

internal sealed record PoliciesRequest(IReadOnlyList<PolicyRequest?>? Policies);

internal sealed record PolicyResponse(
    string Side,
    string Coverage,
    string? InsurerName,
    string? PolicyNumber,
    DateOnly? ValidFrom,
    DateOnly? ValidTo);

internal sealed record PolicyListResponse(IReadOnlyList<PolicyResponse> Policies);
