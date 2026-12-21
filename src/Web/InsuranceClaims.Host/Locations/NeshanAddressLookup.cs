using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.RateLimiting;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Host.Locations;

internal sealed class NeshanAddressLookup(HttpClient client, IConfiguration configuration, NeshanRequestBudget budget,
    IOptionalFeatures features, ICurrentTenant tenant)
    : ICaseAddressLookup
{
    internal const string SearchKey = "Neshan:SearchApiKey";
    internal const string ReverseKey = "Neshan:ReverseApiKey";

    public async Task<Uri?> FrameAsync(CancellationToken token) =>
        tenant.Context is { } current && IsEnabled(configuration) && budget.IsConfigured
        && await features.IsEnabledAsync(PlatformFeatureActions.InteractiveNeshanMap, current.OrganizationId, token)
            ? Providers.Gateway.Origin(configuration["Neshan:FrameOrigin"]) : null;

    internal static bool IsEnabled(IConfiguration configuration) =>
        bool.TryParse(configuration["Neshan:Enabled"], out bool enabled) && enabled;

    internal static string? ReadKey(IConfiguration configuration, string setting) =>
        configuration[setting] is { Length: > 0 and <= 512 } key && !key.Any(c => c is < '!' or > '~') ? key : null;

    public Task<AddressLookupResult<IReadOnlyList<CaseAddressSuggestion>>> SearchAsync(string term, CaseMapPoint center,
        CancellationToken cancellationToken)
    {
        string payload = JsonSerializer.Serialize(new { term, center = new { latitude = center.Latitude, longitude = center.Longitude } });
        return QueryAsync(SearchKey, $"/v3/search?q={Uri.EscapeDataString(payload)}", ParseSearch, cancellationToken);
    }

    public Task<AddressLookupResult<CaseReverseAddress>> ReverseAsync(CaseMapPoint point, CancellationToken cancellationToken)
    {
        string path = FormattableString.Invariant($"/v5/reverse?lat={point.Latitude}&lng={point.Longitude}");
        return QueryAsync(ReverseKey, path, ParseReverse, cancellationToken);
    }

    private async Task<AddressLookupResult<T>> QueryAsync<T>(string setting, string path,
        Func<JsonElement, AddressLookupResult<T>> parse, CancellationToken token) where T : class
    {
        if (!IsEnabled(configuration) || !budget.IsConfigured || ReadKey(configuration, setting) is not string key)
        {
            return new(AddressLookupOutcome.NotConfigured);
        }
        if (tenant.Context is not { } current
            || !await features.IsEnabledAsync(PlatformFeatureActions.InteractiveNeshanMap, current.OrganizationId, token))
        {
            return new(AddressLookupOutcome.NotConfigured);
        }
        if (!budget.TryUseRequest())
        {
            return new(AddressLookupOutcome.RateLimited);
        }

        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Add("Api-Key", key);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, token);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return new(AddressLookupOutcome.RateLimited);
            }
            if (!response.IsSuccessStatusCode)
            {
                return new(AddressLookupOutcome.Unavailable);
            }

            await using Stream content = await response.Content.ReadAsStreamAsync(token);
            using JsonDocument document = await JsonDocument.ParseAsync(content, cancellationToken: token);
            return parse(document.RootElement);
        }
        catch (Exception failure) when (failure is HttpRequestException or JsonException or IOException
            || (failure is OperationCanceledException && !token.IsCancellationRequested))
        {
            return new(AddressLookupOutcome.Unavailable);
        }
    }

    private static AddressLookupResult<IReadOnlyList<CaseAddressSuggestion>> ParseSearch(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("items", out var items)
            || items.ValueKind != JsonValueKind.Array)
        {
            return new(AddressLookupOutcome.Unavailable);
        }

        List<CaseAddressSuggestion> suggestions = [];
        foreach (var item in items.EnumerateArray())
        {
            if (TextOf(item, "title", 200) is not { } title || TextOf(item, "address", 1000) is not { } address
                || !item.TryGetProperty("location", out var location) || ReadPoint(location) is not { } point)
            {
                continue;
            }

            suggestions.Add(new(title, address, point));
            if (suggestions.Count == 20)
            {
                break;
            }
        }

        return items.GetArrayLength() > 0 && suggestions.Count == 0
            ? new(AddressLookupOutcome.Unavailable) : new(AddressLookupOutcome.Found, suggestions);
    }

    private static CaseMapPoint? ReadPoint(JsonElement location)
    {
        if (location.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        decimal? latitude = CoordinateOf(location, "latitude") ?? CoordinateOf(location, "y");
        decimal? longitude = CoordinateOf(location, "longitude") ?? CoordinateOf(location, "x");
        if (latitude is not { } lat || longitude is not { } lng)
        {
            return null;
        }
        CaseMapPoint point = new(lat, lng);
        return point.IsValid() ? point : null;
    }

    private static decimal? CoordinateOf(JsonElement value, string property) =>
        value.TryGetProperty(property, out var item) && item.ValueKind == JsonValueKind.Number && item.TryGetDecimal(out var coordinate)
            ? coordinate : null;

    private static AddressLookupResult<CaseReverseAddress> ParseReverse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return new(AddressLookupOutcome.Unavailable);
        }

        string? address = TextOf(root, "formatted_address", 1000) ?? TextOf(root, "formattedAddress", 1000);
        return address is null ? new(AddressLookupOutcome.NotFound) : new(AddressLookupOutcome.Found, new(address));
    }

    private static string? TextOf(JsonElement element, string property, int maxLength)
    {
        string? text = element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString()?.Trim() : null;
        return text is { Length: > 0 } && text.Length <= maxLength && !text.Any(char.IsControl) ? text : null;
    }
}

internal sealed class NeshanRequestBudget : IDisposable
{
    private readonly FixedWindowRateLimiter? limiter;

    public NeshanRequestBudget(IConfiguration configuration)
    {
        if (int.TryParse(configuration["Neshan:RequestsPerDay"], NumberStyles.None, CultureInfo.InvariantCulture, out int limit) && limit > 0)
        {
            limiter = new(new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit,
                Window = TimeSpan.FromDays(1),
                QueueLimit = 0,
                AutoReplenishment = true,
            });
        }
    }

    internal bool IsConfigured => limiter is not null;

    internal bool TryUseRequest()
    {
        using RateLimitLease? lease = limiter?.AttemptAcquire();
        return lease?.IsAcquired == true;
    }

    public void Dispose() => limiter?.Dispose();
}
