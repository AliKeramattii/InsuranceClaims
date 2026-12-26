using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Globalization;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Cases;

/// <summary>The accident facts of a draft, all optional, exactly as the API takes them.</summary>
public sealed record CaseFacts(
    string? AccidentKind,
    string? LossKind,
    DateTimeOffset? AccidentOccurredAt,
    string? ManualAddress,
    string? RegistrantMobile = null,
    IReadOnlyList<VehicleFact>? Vehicles = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    AccidentPoint? Point = null);

public sealed record AccidentPoint(decimal Latitude, decimal Longitude);
internal sealed record MapFrame(Uri Frame);
public sealed record SuggestedAddress(string Address, AccidentPoint Point, string Title);
internal sealed record AddressList(SuggestedAddress[] Items);
internal sealed record ReverseResult(string Address);

/// <param name="VehicleId">The id the case gave this vehicle; none for one that was just written.</param>
public sealed record VehicleFact(string VehicleModel,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    Guid? VehicleId = null);

public sealed record CaseItem(
    Guid CaseId,
    string State,
    DateTimeOffset CreatedAt,
    string? AccidentKind,
    string? LossKind,
    DateTimeOffset? AccidentOccurredAt,
    string? ManualAddress,
    string? RegistrantMobile = null,
    IReadOnlyList<VehicleFact>? Vehicles = null,
    string? ReviewReadiness = null,
    Guid? DuplicateOfCaseId = null, AccidentPoint? Point = null);

public sealed record CaseFilters(
    string? State = null, string? Readiness = null, Guid? Reference = null,
    DateOnly? CreatedFrom = null, DateOnly? CreatedBefore = null);

/// <param name="Total">All records that match the filters, where the list counts them.</param>
public sealed record CasePage<T>(IReadOnlyList<T> Items, int? NextOffset, int? Total = null);

public sealed record CaseHistoryEvent(Guid ChangeId, string ChangeKind, string? BeforeState,
    string AfterState, DateTimeOffset OccurredAt, Guid ActorAccountId);

/// <summary>
/// One answer of the cases API: the value and its version tag, or the refusal, and for a
/// rejected field the names of the fields at fault. The server's rule texts are never kept.
/// </summary>
public sealed record CaseResult<T>(
    T? Value,
    string? ETag = null,
    ApiError? Error = null,
    IReadOnlyCollection<string>? InvalidFields = null,
    HttpStatusCode Status = HttpStatusCode.OK)
{
    public bool Succeeded => Error is null;

    public bool IsStale => Status == HttpStatusCode.PreconditionFailed;
}

/// <summary>The cases API (wwwroot/openapi/cases.json in the host), called from the same origin.</summary>
public sealed class CaseApi(HttpClient http, AuthApi auth)
{
    internal async Task<CaseResult<T>> LocationAsync<T>(Guid id, string operation, object? body, CancellationToken token)
    {
        if (operation is not ("map" or "search" or "reverse")) throw new ArgumentException(nameof(operation));
        try
        {
            using var response = await auth.SendProtectedAsync(HttpMethod.Post, $"api/cases/{id}/location/{operation}",
                body == null ? null : JsonContent.Create(body), null, token);
            return await ReadAsync<T>(response, HttpStatusCode.OK, token);
        }
        catch (Exception e) when (AuthApi.IsTransportFailure(e, token)) { return Offline<T>(); }
    }

    public const string FieldAccidentKind = "accidentKind";
    public const string FieldLossKind = "lossKind";
    public const string FieldManualAddress = "manualAddress";
    public const string FieldRegistrantMobile = "registrantMobile";
    public const string FieldVehicles = "vehicles";

    /// <summary>The rule the server applies to a mobile number, in ASCII digits.</summary>
    public static bool IsMobile(string digits) =>
        digits.Length == 11 && digits.StartsWith("09", StringComparison.Ordinal) && digits.All(char.IsAsciiDigit);

    public Task<CaseResult<CasePage<CaseItem>>> ListAsync(
        CaseFilters filters, int offset, int limit, CancellationToken cancellationToken = default)
    {
        KeyValuePair<string, string?>[] query =
        [
            new("state", filters.State),
            new("reviewReadiness", filters.Readiness),
            new("reference", filters.Reference?.ToString("D")),
            new("createdFrom", filters.CreatedFrom?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new("createdBefore", filters.CreatedBefore?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new("offset", offset == 0 ? null : offset.ToString(CultureInfo.InvariantCulture)),
            new("limit", limit.ToString(CultureInfo.InvariantCulture)),
        ];
        string parameters = string.Join('&', query.Where(x => !string.IsNullOrEmpty(x.Value))
            .Select(x => $"{x.Key}={Uri.EscapeDataString(x.Value!)}"));
        return ReadPageAsync<CaseItem>($"api/cases?{parameters}", cancellationToken);
    }

    public Task<CaseResult<CasePage<CaseHistoryEvent>>> HistoryAsync(
        Guid caseId, int offset, int limit, CancellationToken token = default) =>
        ReadPageAsync<CaseHistoryEvent>(FormattableString.Invariant($"api/cases/{caseId}/history?offset={offset}&limit={limit}"), token);

    private async Task<CaseResult<CasePage<T>>> ReadPageAsync<T>(string path, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(path, cancellationToken);
            return await ReadAsync<CasePage<T>>(response, HttpStatusCode.OK, cancellationToken);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            return Offline<CasePage<T>>();
        }
    }

    public async Task<CaseResult<CaseItem>> GetAsync(Guid caseId, CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync($"api/cases/{caseId}", cancellationToken);
            return await ReadAsync<CaseItem>(response, HttpStatusCode.OK, cancellationToken);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            return Offline<CaseItem>();
        }
    }

    /// <summary>
    /// Creates a draft. The key identifies this attempt, so sending it again after a lost answer
    /// returns the same case instead of making a second one; the caller keeps it until it succeeds.
    /// </summary>
    public async Task<CaseResult<CaseItem>> CreateAsync(
        CaseFacts facts, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await auth.SendProtectedAsync(
                HttpMethod.Post,
                "api/cases",
                JsonContent.Create(facts),
                new CommandHeaders(IdempotencyKey: idempotencyKey).Apply,
                cancellationToken);
            return await ReadAsync<CaseItem>(response, HttpStatusCode.Created, cancellationToken);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            return Offline<CaseItem>();
        }
    }

    /// <summary>Saves the facts if the case is still at <paramref name="eTag"/>; otherwise it is stale.</summary>
    public Task<CaseResult<CaseItem>> UpdateAsync(
        Guid caseId, CaseFacts facts, string eTag, CancellationToken cancellationToken = default) =>
        ReplaceFactsAsync($"api/cases/{caseId}/accident-facts", facts, eTag, cancellationToken);

    public Task<CaseResult<CaseItem>> CorrectRegistrationAsync(
        Guid caseId, CaseFacts facts, string eTag, CancellationToken cancellationToken = default) =>
        ReplaceFactsAsync($"api/cases/{caseId}/registration-facts", facts, eTag, cancellationToken);

    private async Task<CaseResult<CaseItem>> ReplaceFactsAsync(
        string path, CaseFacts facts, string eTag, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await auth.SendProtectedAsync(
                HttpMethod.Put,
                path,
                JsonContent.Create(facts),
                new CommandHeaders(Version: eTag).Apply,
                cancellationToken);
            return await ReadAsync<CaseItem>(response, HttpStatusCode.OK, cancellationToken);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            return Offline<CaseItem>();
        }
    }

    /// <summary>Registers the draft if it is still at <paramref name="eTag"/>: Draft becomes Open.</summary>
    public async Task<CaseResult<CaseItem>> RegisterAsync(
        Guid caseId, string eTag, CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await auth.SendProtectedAsync(
                HttpMethod.Post,
                $"api/cases/{caseId}/register",
                null,
                new CommandHeaders(Version: eTag).Apply,
                cancellationToken);
            return await ReadAsync<CaseItem>(response, HttpStatusCode.OK, cancellationToken);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            return Offline<CaseItem>();
        }
    }

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    internal static async Task<CaseResult<T>> ReadAsync<T>(
        HttpResponseMessage response, HttpStatusCode expected, CancellationToken cancellationToken)
    {
        if (response.StatusCode != expected)
        {
            return await RefusedAsync<T>(response, cancellationToken);
        }

        T? item = await response.Content.ReadFromJsonAsync<T>(Web, cancellationToken);
        return item is null
            ? Offline<T>()
            : new CaseResult<T>(item, CommandHeaders.ReadVersion(response), Status: response.StatusCode);
    }

    private static async Task<CaseResult<T>> RefusedAsync<T>(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ApiError error = await AuthApi.ReadErrorAsync(response, cancellationToken);
        return new CaseResult<T>(default, null, error, error.InvalidFields, response.StatusCode);
    }

    internal static CaseResult<T> Offline<T>() =>
        new(default, null, new ApiError(ApiError.Network), null, HttpStatusCode.ServiceUnavailable);
}
