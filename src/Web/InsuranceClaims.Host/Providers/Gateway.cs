using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace InsuranceClaims.Host.Providers;

// One fixed, operator-approved destination per capability. No automatic resend, cookies or redirects.
internal sealed class Gateway(string name, Uri endpoint, string credential, IHttpClientFactory clients, ILogger<Gateway> log)
{
    internal static Uri? Origin(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && uri.HostNameType == UriHostNameType.Dns && !uri.IsLoopback && uri.UserInfo == ""
        && uri.Query == "" && uri.Fragment == "" && uri.AbsolutePath == "/" && uri.IsDefaultPort
            ? uri : null;

    internal async Task<byte[]> SendAsync(HttpMethod method, string path, HttpContent? content,
        HttpStatusCode expected, CancellationToken token, Guid? key = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(endpoint, path)) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
        if (key.HasValue) request.Headers.Add("Idempotency-Key", key.Value.ToString("N"));
        if (method == HttpMethod.Put) request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        using var client = clients.CreateClient("private-" + name);
        try
        {
            using var response = await client.SendAsync(request, token);
            if (response.StatusCode != expected) throw new InvalidDataException();
            return await response.Content.ReadAsByteArrayAsync(token);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException
            || ex is OperationCanceledException && !token.IsCancellationRequested)
        {
            log.LogWarning("Provider {Capability} did not confirm operation ({Failure})", name, ex.GetType().Name);
            throw new InvalidOperationException("Provider did not confirm operation.");
        }
    }

    internal async Task<JsonElement> PostAsync(string path, HttpContent content, CancellationToken token, Guid? key = null)
    {
        var bytes = await SendAsync(HttpMethod.Post, path, content, HttpStatusCode.OK, token, key);
        try
        {
            var result = JsonSerializer.Deserialize<JsonElement>(bytes);
            if (result.ValueKind == JsonValueKind.Object && result.EnumerateObject().Select(x => x.Name).Distinct().Count()
                == result.EnumerateObject().Count()) return result;
        }
        catch (JsonException) { }
        log.LogWarning("Provider {Capability} returned an invalid receipt", name);
        throw new InvalidOperationException("Invalid provider receipt.");
    }

    internal static string? Field(JsonElement result, string field) =>
        result.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
