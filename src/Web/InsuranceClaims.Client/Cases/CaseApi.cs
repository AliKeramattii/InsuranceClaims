using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Cases;

/// <summary>The accident facts of a draft, all optional, exactly as the API takes them.</summary>
public sealed record CaseFacts(
    string? AccidentKind,
    string? LossKind,
    DateTimeOffset? AccidentOccurredAt,
    string? ManualAddress,
    string? RegistrantMobile = null,
    IReadOnlyList<VehicleFact>? Vehicles = null);

public sealed record VehicleFact(string VehicleModel);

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
    Guid? DuplicateOfCaseId = null);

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
    public const string FieldAccidentKind = "accidentKind";
    public const string FieldLossKind = "lossKind";
    public const string FieldManualAddress = "manualAddress";
    public const string FieldRegistrantMobile = "registrantMobile";
    public const string FieldVehicles = "vehicles";

    public Task<CaseResult<IReadOnlyList<CaseItem>>> ListAsync(CancellationToken cancellationToken = default) =>
        ListAsync("api/cases", cancellationToken);

    public Task<CaseResult<IReadOnlyList<CaseItem>>> ListForReviewAsync(
        string? state, string? readiness, CancellationToken cancellationToken = default)
    {
        List<string> filters = [];
        if (!string.IsNullOrEmpty(state))
        {
            filters.Add($"state={Uri.EscapeDataString(state)}");
        }

        if (!string.IsNullOrEmpty(readiness))
        {
            filters.Add($"reviewReadiness={Uri.EscapeDataString(readiness)}");
        }

        return ListAsync(filters.Count == 0 ? "api/cases" : $"api/cases?{string.Join('&', filters)}", cancellationToken);
    }

    private async Task<CaseResult<IReadOnlyList<CaseItem>>> ListAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(path, cancellationToken);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return await RefusedAsync<IReadOnlyList<CaseItem>>(response, cancellationToken);
            }

            JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            List<CaseItem> items = [.. body.GetProperty("items").Deserialize<List<CaseItem>>(Web)!];
            return new CaseResult<IReadOnlyList<CaseItem>>(items);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            return Offline<IReadOnlyList<CaseItem>>();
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
                request => request.Headers.Add("Idempotency-Key", idempotencyKey),
                cancellationToken);
            return await ReadAsync<CaseItem>(response, HttpStatusCode.Created, cancellationToken);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            return Offline<CaseItem>();
        }
    }

    /// <summary>Saves the facts if the case is still at <paramref name="eTag"/>; otherwise it is stale.</summary>
    public async Task<CaseResult<CaseItem>> UpdateAsync(
        Guid caseId, CaseFacts facts, string eTag, CancellationToken cancellationToken = default)
    {
        try
        {
            using HttpResponseMessage response = await auth.SendProtectedAsync(
                HttpMethod.Put,
                $"api/cases/{caseId}/accident-facts",
                JsonContent.Create(facts),
                request => request.Headers.TryAddWithoutValidation("If-Match", eTag),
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
                request => request.Headers.TryAddWithoutValidation("If-Match", eTag),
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
            : new CaseResult<T>(item, response.Headers.ETag?.ToString(), Status: response.StatusCode);
    }

    private static async Task<CaseResult<T>> RefusedAsync<T>(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        JsonElement? problem = await AuthApi.ReadProblemAsync(response, cancellationToken);
        List<string>? fields = problem is { ValueKind: JsonValueKind.Object } body
            && body.TryGetProperty("errors", out JsonElement errors)
            && errors.ValueKind == JsonValueKind.Object
                ? [.. errors.EnumerateObject().Select(x => x.Name)]
                : null;
        return new CaseResult<T>(default, null, AuthApi.ErrorOf(problem), fields, response.StatusCode);
    }

    internal static CaseResult<T> Offline<T>() =>
        new(default, null, new ApiError(ApiError.Network), null, HttpStatusCode.ServiceUnavailable);
}
