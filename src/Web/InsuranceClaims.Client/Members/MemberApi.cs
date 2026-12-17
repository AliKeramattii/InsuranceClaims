using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using InsuranceClaims.Client.Auth;

namespace InsuranceClaims.Client.Members;

public sealed record MemberRow(Guid MembershipId, string? LoginIdentifier, string State, IReadOnlyList<string> Roles);

public sealed record MemberPage(IReadOnlyList<MemberRow> Items, int Page, int PageSize, int Total, bool CanAdd)
{
    public bool HasNext => (long)Page * PageSize < Total && Page < 1_000_000;
}

public sealed record MemberActions(bool CanChangeRoles, bool CanDeactivate);

public sealed record MemberDetail(
    Guid MembershipId,
    string? LoginIdentifier,
    string State,
    IReadOnlyList<string> Roles,
    DateTimeOffset? EffectiveFrom,
    DateTimeOffset? EffectiveUntil,
    MemberActions? Actions);

public sealed record MemberResult<T>(T? Value, string? ETag, HttpStatusCode Status, ApiError? Error = null)
    where T : class;

/// <summary>Same-origin member administration. The server derives the tenant from the session.</summary>
public sealed class MemberApi(HttpClient http, AuthApi auth)
{
    public Task<MemberResult<MemberPage>> ListAsync(int page, CancellationToken cancellationToken) =>
        ReadAsync<MemberPage>(
            () => http.GetAsync(string.Create(CultureInfo.InvariantCulture, $"api/members?page={page}"), cancellationToken),
            HttpStatusCode.OK, requiresVersion: false, cancellationToken);

    public Task<MemberResult<MemberDetail>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        ReadAsync<MemberDetail>(() => http.GetAsync($"api/members/{id}", cancellationToken),
            HttpStatusCode.OK, requiresVersion: true, cancellationToken);

    public Task<MemberResult<MemberDetail>> AddAsync(
        string loginIdentifier, string[] roles, string key, CancellationToken cancellationToken) =>
        ChangeAsync(HttpMethod.Post, "api/members", JsonContent.Create(new { loginIdentifier, roles }),
            new CommandHeaders(IdempotencyKey: key), HttpStatusCode.Created, cancellationToken);

    public Task<MemberResult<MemberDetail>> ChangeRolesAsync(
        Guid id, string[] roles, string version, CancellationToken cancellationToken) =>
        ChangeAsync(HttpMethod.Put, $"api/members/{id}/roles", JsonContent.Create(new { roles }),
            new CommandHeaders(Version: version), HttpStatusCode.OK, cancellationToken);

    public Task<MemberResult<MemberDetail>> DeactivateAsync(
        Guid id, string version, CancellationToken cancellationToken) =>
        ChangeAsync(HttpMethod.Post, $"api/members/{id}/deactivate", null,
            new CommandHeaders(Version: version), HttpStatusCode.OK, cancellationToken);

    private async Task<MemberResult<MemberDetail>> ChangeAsync(
        HttpMethod method, string path, HttpContent? content, CommandHeaders headers,
        HttpStatusCode expected, CancellationToken cancellationToken)
    {
        using (content)
        {
            return await ReadAsync<MemberDetail>(
                () => auth.SendProtectedAsync(method, path, content, headers.Apply, cancellationToken),
                expected, requiresVersion: true, cancellationToken);
        }
    }

    private static async Task<MemberResult<T>> ReadAsync<T>(
        Func<Task<HttpResponseMessage>> send, HttpStatusCode expected, bool requiresVersion,
        CancellationToken cancellationToken) where T : class
    {
        try
        {
            using HttpResponseMessage response = await send();
            if (response.StatusCode != expected)
            {
                ApiError error = await AuthApi.ReadErrorAsync(response, cancellationToken);
                return new(null, null, response.StatusCode, error);
            }

            T? body = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            string? version = CommandHeaders.ReadVersion(response);
            if (body is not null && (!requiresVersion || version is not null))
            {
                return new(body, version, response.StatusCode);
            }
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, cancellationToken))
        {
            // Return the same recoverable error as an absent or incomplete response.
        }

        return new(null, null, HttpStatusCode.ServiceUnavailable, new ApiError(ApiError.Network));
    }
}
