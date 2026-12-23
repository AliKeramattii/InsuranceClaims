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

public sealed record MemberActions(bool CanChangeRoles, bool CanDeactivate, bool CanResetPassword = false);

public sealed record MemberDetail(
    Guid MembershipId,
    string? LoginIdentifier,
    string State,
    IReadOnlyList<string> Roles,
    DateTimeOffset? EffectiveFrom,
    DateTimeOffset? EffectiveUntil,
    MemberActions? Actions);

/// <summary>A class, so that formatting it cannot print the password.</summary>
public sealed class MemberCredential(MemberDetail member, string? temporaryPassword, DateTimeOffset? expiresAt)
{
    public MemberDetail Member { get; } = member;
    public string? TemporaryPassword { get; } = temporaryPassword;
    public DateTimeOffset? ExpiresAt { get; } = expiresAt;
}

public sealed record MemberResult<T>(T? Value, string? ETag, HttpStatusCode Status, ApiError? Error = null)
    where T : class;

/// <summary>Same-origin member administration. The server derives the tenant from the session.</summary>
public sealed class MemberApi(HttpClient http, AuthApi auth)
{
    public Task<MemberResult<MemberPage>> ListAsync(int page, CancellationToken cancellationToken, bool insurer = false) =>
        ReadAsync<MemberPage>(
            () => http.GetAsync(string.Create(CultureInfo.InvariantCulture, $"{Path(insurer)}?page={page}"), cancellationToken),
            HttpStatusCode.OK, requiresVersion: false, cancellationToken);

    public Task<MemberResult<MemberDetail>> GetAsync(Guid id, CancellationToken cancellationToken, bool insurer = false) =>
        ReadAsync<MemberDetail>(() => http.GetAsync($"{Path(insurer)}/{id}", cancellationToken),
            HttpStatusCode.OK, requiresVersion: true, cancellationToken);

    public Task<MemberResult<MemberDetail>> AddAsync(
        string loginIdentifier, string[] roles, string key, CancellationToken cancellationToken, bool insurer = false) =>
        ChangeAsync<MemberDetail>(HttpMethod.Post, Path(insurer), JsonContent.Create(new { loginIdentifier, roles }),
            new CommandHeaders(IdempotencyKey: key), HttpStatusCode.Created, cancellationToken);

    public Task<MemberResult<MemberCredential>> CreateAccountAsync(
        string loginIdentifier, string mobile, string[] roles, string key, CancellationToken cancellationToken, bool insurer = false) =>
        ChangeAsync<MemberCredential>(HttpMethod.Post, $"{Path(insurer)}/accounts",
            JsonContent.Create(new { loginIdentifier, mobile, roles }),
            new CommandHeaders(IdempotencyKey: key), HttpStatusCode.Created, cancellationToken);

    public Task<MemberResult<MemberCredential>> ResetPasswordAsync(
        Guid id, string version, string freshCode, CancellationToken cancellationToken, bool insurer = false) =>
        ChangeAsync<MemberCredential>(HttpMethod.Post, $"{Path(insurer)}/{id}/password-reset", null,
            new CommandHeaders(Version: version, FreshCode: freshCode), HttpStatusCode.OK, cancellationToken);

    public Task<MemberResult<MemberDetail>> ChangeRolesAsync(
        Guid id, string[] roles, string version, CancellationToken cancellationToken, bool insurer = false, string? freshCode = null) =>
        ChangeAsync<MemberDetail>(HttpMethod.Put, $"{Path(insurer)}/{id}/roles", JsonContent.Create(new { roles }),
            new CommandHeaders(Version: version, FreshCode: freshCode), HttpStatusCode.OK, cancellationToken);

    public Task<MemberResult<MemberDetail>> DeactivateAsync(
        Guid id, string version, CancellationToken cancellationToken, bool insurer = false, string? freshCode = null) =>
        ChangeAsync<MemberDetail>(HttpMethod.Post, $"{Path(insurer)}/{id}/deactivate", null,
            new CommandHeaders(Version: version, FreshCode: freshCode), HttpStatusCode.OK, cancellationToken);

    private static string Path(bool insurer) => insurer ? "api/insurer/members" : "api/members";

    private async Task<MemberResult<T>> ChangeAsync<T>(
        HttpMethod method, string path, HttpContent? content, CommandHeaders headers,
        HttpStatusCode expected, CancellationToken cancellationToken) where T : class
    {
        using (content)
        {
            return await ReadAsync<T>(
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
