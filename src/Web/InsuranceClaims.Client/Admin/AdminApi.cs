using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Admin;

internal sealed record AdminResult<T>(T? Value, string? Version, HttpStatusCode Status, ApiError? Error = null);

/// <summary>Same-origin administration. Paths are supplied by the workspace, with typed identifiers.</summary>
internal sealed class AdminApi(HttpClient http, AuthApi auth)
{
    internal Task<AdminResult<T>> ReadAsync<T>(string path, CancellationToken token) =>
        ReadResponseAsync<T>(() => http.GetAsync(path, token), token);

    internal async Task<AdminResult<T>> WriteAsync<T>(HttpMethod method, string path, object? body,
        string version, string? freshCode, CancellationToken token)
    {
        using var content = body is null ? null : JsonContent.Create(body);
        CommandHeaders headers = new(Version: version, FreshCode: freshCode);
        return await ReadResponseAsync<T>(() => auth.SendProtectedAsync(method, path, content, headers.Apply, token), token);
    }

    internal async Task<bool> CanReadAsync(string path, CancellationToken token)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, token);
            return response.StatusCode == HttpStatusCode.OK;
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, token))
        {
            return false;
        }
    }

    private static async Task<AdminResult<T>> ReadResponseAsync<T>(
        Func<Task<HttpResponseMessage>> send, CancellationToken token)
    {
        try
        {
            using HttpResponseMessage response = await send();
            if (!response.IsSuccessStatusCode)
            {
                return new(default, null, response.StatusCode, await AuthApi.ReadErrorAsync(response, token));
            }

            var value = await response.Content.ReadFromJsonAsync<T>(token);
            return new(value, CommandHeaders.ReadVersion(response), response.StatusCode,
                value is null ? new ApiError(ApiError.Unknown) : null);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, token))
        {
            return new(default, null, HttpStatusCode.ServiceUnavailable, new ApiError(ApiError.Network));
        }
    }
}
