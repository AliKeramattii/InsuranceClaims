using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Client.Branding;

namespace InsuranceClaims.Client.Auth;

/// <summary>What the server says about the current session.</summary>
public sealed record SessionInfo(string AuthLevel, string? OrganizationName, BrandInfo? Brand = null);

/// <summary>The brand of the session's organization, as the server has it configured.</summary>
public sealed record BrandInfo(
    string? Key, string? ProductName, string? LogoPath, string? PrimaryColor, string? AccentColor);

/// <summary>A refusal: the stable code of the problem document and the id that finds it in the log.</summary>
public sealed record ApiError(string Code, string? TraceId = null)
{
    public IReadOnlyList<string>? InvalidFields { get; init; }
    public TimeSpan? RetryAfter { get; init; }

    public const string Network = "network";

    public const string Unknown = "unknown";
}

/// <summary>A question of the server's own CAPTCHA. The server alone knows the answer.</summary>
public sealed record CaptchaQuestion(string ChallengeId, string Question);

public sealed record MembershipChoice(Guid MembershipId, string OrganizationName);

public enum SignInStep
{
    SignedIn,
    CodeRequired,
    PasswordChangeRequired,
    MembershipRequired,
    Failed,
}

public sealed record SignInResult(
    SignInStep Step, ApiError? Error = null, IReadOnlyList<MembershipChoice>? Memberships = null, CodeSent? Code = null);

/// <summary>A code is on its way. A class of its own instance each time, so that a new code is told from the last.</summary>
/// <param name="Wait">How long until another may be asked for; null when the server offers none here.</param>
/// <param name="MaskedPhone">For staff, the end of the number it went to.</param>
public sealed record CodeSent(TimeSpan? Wait = null, string? MaskedPhone = null, bool PasswordChangeRequired = false);

/// <summary>
/// The authentication API (wwwroot/openapi/auth.json in the host), called from the same origin: the
/// browser keeps the HttpOnly cookies and sends them itself, so this code never sees the session.
/// </summary>
public sealed class AuthApi(HttpClient http)
{
    private const string MembershipSelectionCode = "membership_selection_required";

    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);

    /// <summary>The current session, or null when there is none or it cannot be confirmed.</summary>
    public async Task<SessionInfo?> GetSessionAsync(CancellationToken cancellationToken = default) =>
        (await ReadSessionAsync(cancellationToken)).Session;

    /// <summary>A missing session is normal on the sign-in page. Other failures can be shown there.</summary>
    internal async Task<(SessionInfo? Session, ApiError? Error)> ReadSessionAsync(
        CancellationToken cancellationToken = default, string? brandKey = null)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(AuthPath("session", brandKey), cancellationToken);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                SessionInfo? session = await response.Content.ReadFromJsonAsync<SessionInfo>(cancellationToken);
                return session is null ? (null, new ApiError(ApiError.Unknown)) : (session, null);
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return (null, null);
            }

            ApiError problem = await ReadErrorAsync(response, cancellationToken);
            return (null, response.StatusCode == HttpStatusCode.Forbidden
                ? new ApiError("access_denied", problem.TraceId)
                : problem);
        }
        catch (Exception error) when (IsTransportFailure(error, cancellationToken))
        {
            return (null, new ApiError(ApiError.Network));
        }
    }

    /// <summary>A question for one attempt at the action; neither a question nor an error where the server asks none.</summary>
    internal async Task<(CaptchaQuestion? Question, ApiError? Error)> CreateCaptchaAsync(string action, CancellationToken cancellationToken)
    {
        try
        {
            using var content = JsonContent.Create(new { action });
            using HttpResponseMessage response = await PostAsync("api/auth/staff/captcha", content, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                return (null, null);
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                return (null, await ReadErrorAsync(response, cancellationToken));
            }

            CaptchaQuestion? question = await response.Content.ReadFromJsonAsync<CaptchaQuestion>(cancellationToken);
            return question is { ChallengeId.Length: > 0, Question.Length: > 0 } ? (question, null) : (null, new(ApiError.Unknown));
        }
        catch (Exception error) when (IsTransportFailure(error, cancellationToken))
        {
            return (null, new(ApiError.Network));
        }
    }

    public async Task<SignInResult> SignInAsync(
        string loginIdentifier,
        string password,
        string captchaResponse,
        Guid? membershipId,
        CancellationToken cancellationToken = default,
        bool platform = false)
    {
        try
        {
            using HttpResponseMessage response = await PostAsync(
                "api/auth/staff/sign-in",
                platform
                    ? JsonContent.Create(new { loginIdentifier, password, captchaResponse, platform })
                    : JsonContent.Create(new { loginIdentifier, password, captchaResponse, membershipId }),
                cancellationToken);
            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                return new SignInResult(SignInStep.SignedIn);
            }

            if (response.StatusCode == HttpStatusCode.Accepted)
            {
                CodeSent code = await ReadCodeSentAsync(response, cancellationToken);
                return new SignInResult(
                    code.PasswordChangeRequired ? SignInStep.PasswordChangeRequired : SignInStep.CodeRequired, Code: code);
            }

            JsonElement? problem = await ReadProblemAsync(response, cancellationToken);
            ApiError error = ErrorOf(response, problem);
            return error.Code == MembershipSelectionCode && MembershipsOf(problem!.Value) is { Count: > 0 } choices
                ? new SignInResult(SignInStep.MembershipRequired, Memberships: choices)
                : new SignInResult(SignInStep.Failed, error);
        }
        catch (Exception error) when (IsTransportFailure(error, cancellationToken))
        {
            return new SignInResult(SignInStep.Failed, new ApiError(ApiError.Network));
        }
    }

    /// <summary>Null when the code was accepted and the session has begun.</summary>
    public Task<ApiError?> CompleteSignInAsync(string code, CancellationToken cancellationToken = default) =>
        ExpectNoContentAsync("api/auth/staff/otp", JsonContent.Create(new { code }), cancellationToken);

    /// <summary>Null when the temporary password was replaced. It starts no session.</summary>
    public Task<ApiError?> ReplaceTemporaryPasswordAsync(
        string code, string newPassword, CancellationToken cancellationToken = default) =>
        ExpectNoContentAsync("api/auth/staff/password", JsonContent.Create(new { code, newPassword }), cancellationToken);

    /// <summary>An answer without a readable body means the ordinary code step, without another code.</summary>
    private static async Task<CodeSent> ReadCodeSentAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            if (JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(cancellationToken))
                is not { ValueKind: JsonValueKind.Object } body)
            {
                return new();
            }

            // Both times are the server's. Their distance needs no clock here: a code lives five minutes.
            TimeSpan? wait = body.TryGetProperty("resendAt", out JsonElement next) && next.TryGetDateTimeOffset(out DateTimeOffset resendAt)
                && body.TryGetProperty("expiresAt", out JsonElement end) && end.TryGetDateTimeOffset(out DateTimeOffset expiresAt)
                    ? CodeLifetime - (expiresAt - resendAt) : null;
            return new(wait < TimeSpan.Zero ? TimeSpan.Zero : wait, Text(body, "maskedPhone"),
                body.TryGetProperty("passwordChangeRequired", out JsonElement required) && required.ValueKind == JsonValueKind.True);
        }
        catch (JsonException)
        {
            return new();
        }
    }

    /// <summary>Another code for the staff sign-in this browser has begun; its cookie is all that names it.</summary>
    internal Task<(CodeSent? Code, ApiError? Error)> ResendStaffAsync(CancellationToken cancellationToken = default) =>
        RequestCodeAsync("api/auth/staff/resend", null, cancellationToken);

    /// <summary>The first code of a personal sign-in, and every later one.</summary>
    internal async Task<(CodeSent? Code, ApiError? Error)> StartPersonalAsync(string mobile, string? brandKey, CancellationToken token)
    {
        using var content = JsonContent.Create(new { mobile });
        return await RequestCodeAsync(AuthPath("personal/sign-in", brandKey), content, token);
    }

    private async Task<(CodeSent? Code, ApiError? Error)> RequestCodeAsync(string path, HttpContent? content, CancellationToken token)
    {
        try
        {
            using HttpResponseMessage response = await PostAsync(path, content, token);
            return response.StatusCode == HttpStatusCode.Accepted
                ? (await ReadCodeSentAsync(response, token), null) : (null, await ReadErrorAsync(response, token));
        }
        catch (Exception error) when (IsTransportFailure(error, token))
        {
            return (null, new ApiError(ApiError.Network));
        }
    }

    internal Task<ApiError?> CompletePersonalAsync(string mobile, string code, string? brandKey, CancellationToken token) =>
        ExpectNoContentAsync(AuthPath("personal/otp", brandKey), JsonContent.Create(new { mobile, code }), token);

    private static string AuthPath(string operation, string? brandKey)
    {
        if (brandKey is null)
        {
            return $"api/auth/{operation}";
        }

        return BrandSettings.IsKey(brandKey) ? $"b/{brandKey}/api/auth/{operation}"
            : throw new ArgumentException("Invalid brokerage key.", nameof(brandKey));
    }

    /// <summary>Starts the challenge for one operation, target and quoted version.</summary>
    public async Task<(DateTimeOffset? ExpiresAt, ApiError? Error)> StartFreshActionAsync(
        FreshAction action, CancellationToken cancellationToken = default)
    {
        try
        {
            using var content = JsonContent.Create(action);
            using HttpResponseMessage response = await PostAsync("api/auth/fresh-action", content, cancellationToken);
            if (response.StatusCode != HttpStatusCode.Accepted)
            {
                return (null, await ReadErrorAsync(response, cancellationToken));
            }

            FreshActionExpiry? expiry = await response.Content.ReadFromJsonAsync<FreshActionExpiry>(cancellationToken);
            return expiry is { ExpiresAt: var at } && at != default ? (at, null) : (null, new(ApiError.Unknown));
        }
        catch (Exception error) when (IsTransportFailure(error, cancellationToken))
        {
            return (null, new(ApiError.Network));
        }
    }

    /// <summary>Null when the session has ended.</summary>
    public async Task<ApiError?> SignOutAsync(
        CancellationToken cancellationToken = default, bool all = false, string? brandKey = null)
    {
        ApiError? error = await ExpectNoContentAsync(AuthPath(all ? "sign-out-all" : "sign-out", brandKey), null, cancellationToken);

        // There was no session left to end.
        return error?.Code == "authentication_required" ? null : error;
    }

    private async Task<ApiError?> ExpectNoContentAsync(
        string path, HttpContent? content, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await PostAsync(path, content, cancellationToken);
            return response.StatusCode == HttpStatusCode.NoContent
                ? null
                : await ReadErrorAsync(response, cancellationToken);
        }
        catch (Exception error) when (IsTransportFailure(error, cancellationToken))
        {
            return new ApiError(ApiError.Network);
        }
    }

    /// <summary>
    /// The antiforgery token belongs to the current identity, which signing in or out changes, so it
    /// is fetched for each request and kept nowhere. A refusal of the fetch is returned as the answer.
    /// </summary>
    private Task<HttpResponseMessage> PostAsync(
        string path, HttpContent? content, CancellationToken cancellationToken) =>
        SendProtectedAsync(HttpMethod.Post, path, content, null, cancellationToken);

    /// <summary>A change request with its antiforgery token; shared with the business APIs of the client.</summary>
    internal async Task<HttpResponseMessage> SendProtectedAsync(
        HttpMethod method,
        string path,
        HttpContent? content,
        Action<HttpRequestMessage>? configure,
        CancellationToken cancellationToken)
    {
        // Each path-scoped API uses a token for that same destination.
        string tokenPath = "api/auth/antiforgery";
        if (path.StartsWith("b/", StringComparison.Ordinal) && path.IndexOf("/api/", StringComparison.Ordinal) is > 2 and var end
            && Branding.BrandSettings.IsKey(path[2..end]))
        {
            tokenPath = path[..(end + 1)] + tokenPath;
        }

        using HttpRequestMessage request = new(method, path) { Content = content };
        HttpResponseMessage issued = await http.GetAsync(tokenPath, cancellationToken);
        if (issued.StatusCode != HttpStatusCode.OK)
        {
            return issued;
        }

        using (issued)
        {
            JsonElement token = await issued.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            if (token.GetProperty("headerName").GetString() != "X-CSRF-TOKEN")
            {
                throw new JsonException("Unexpected antiforgery header.");
            }

            request.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString());
            configure?.Invoke(request);
            return await http.SendAsync(request, cancellationToken);
        }
    }

    private static async Task<JsonElement?> ReadProblemAsync(
        HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentType?.MediaType != "application/problem+json")
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<JsonElement>(
                await response.Content.ReadAsStringAsync(cancellationToken));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ApiError ErrorOf(JsonElement? problem) =>
        problem is { ValueKind: JsonValueKind.Object } body && Text(body, "code") is string code
            ? new ApiError(code, Text(body, "traceId"))
            : new ApiError(ApiError.Unknown);

    internal static async Task<ApiError> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        ErrorOf(response, await ReadProblemAsync(response, cancellationToken));

    private static ApiError ErrorOf(HttpResponseMessage response, JsonElement? problem)
    {
        ApiError error = ErrorOf(problem);
        return error with
        {
            Code = error.Code != ApiError.Unknown ? error.Code : response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "authentication_required",
                HttpStatusCode.Forbidden => "access_denied",
                HttpStatusCode.PreconditionFailed => "stale_version",
                HttpStatusCode.TooManyRequests => "rate_limited",
                HttpStatusCode.ServiceUnavailable => "dependency_unavailable",
                _ => ApiError.Unknown,
            },
            InvalidFields = problem is { ValueKind: JsonValueKind.Object } body
                && body.TryGetProperty("errors", out JsonElement fields) && fields.ValueKind == JsonValueKind.Object
                    ? [.. fields.EnumerateObject().Select(field => field.Name)]
                    : null,
            RetryAfter = response.Headers.RetryAfter is { } retry
                ? retry.Delta ?? retry.Date - DateTimeOffset.UtcNow
                : null,
        };
    }

    private sealed record FreshActionExpiry(DateTimeOffset ExpiresAt);

    private static List<MembershipChoice> MembershipsOf(JsonElement problem) =>
        problem.TryGetProperty("memberships", out JsonElement list) && list.ValueKind == JsonValueKind.Array
            ? [.. list.EnumerateArray().Select(x => new MembershipChoice(
                x.GetProperty("membershipId").GetGuid(), x.GetProperty("organizationName").GetString()!))]
            : [];

    internal static string? Text(JsonElement body, string name) =>
        body.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>No answer, a timeout, or an answer that is not what the contract says.</summary>
    internal static bool IsTransportFailure(Exception error, CancellationToken cancellationToken) =>
        error is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException
        || (error is OperationCanceledException && !cancellationToken.IsCancellationRequested);
}
