using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Client.Layout;
using InsuranceClaims.Client.Portal;

namespace InsuranceClaims.Client.Auth;

/// <summary>
/// What the server last answered about the areas this session can open, asked once and shared by the
/// menu, the dashboard and the administration page. The session itself names no role or permission, so
/// each area is still found by asking it; an area that the kind of session rules out is not asked.
/// This only decides which links are shown. The server checks every request again, so an answer that
/// has grown old can show a link that is then refused, and never data.
/// </summary>
public sealed class SessionAccess(HttpClient http, SessionAuthenticationStateProvider session)
{
    /// <summary>The first question. Its refusal also tells a brokerage membership from an insurer one.</summary>
    internal const string Cases = "api/cases?limit=1";
    internal const string Assignments = "api/assignments/mine?limit=1";
    internal const string InsurerReferrals = "api/insurer/claim-referrals?limit=1";

    private const string UnreadCount = "api/notifications/unread-count";
    private static readonly TimeSpan AnswerLife = TimeSpan.FromMinutes(5);

    // Long enough for the menu and the page beside it, short enough that every page shows a new count.
    private static readonly TimeSpan InboxLife = TimeSpan.FromSeconds(2);

    private readonly Dictionary<string, (long Asked, Task<Answer> Answer)> answers = [];
    private (long Asked, Task<InboxStatus> Status)? inbox;
    private (string? Level, string? Organization) owner;

    /// <summary>Whether the area answered. A failure to reach the server counts as no.</summary>
    public async Task<bool> CanReadAsync(string path) => (await AnswerAsync(path)).Status == HttpStatusCode.OK;

    /// <summary>Whether the server refused this area, or the kind of session rules it out. Not true for a failure.</summary>
    public async Task<bool> IsDeniedAsync(string path) => (await AnswerAsync(path)).Status == HttpStatusCode.Forbidden;

    /// <summary>Whether the area is known to be closed without asking it: ruled out, or refused before.</summary>
    public async Task<bool> IsKnownDeniedAsync(string path) =>
        await RuledOutAsync(path) || (Fresh(path) is { } known && (await known).Status == HttpStatusCode.Forbidden);

    /// <summary>Keeps a refusal that a page met itself, so that it is not asked again at every visit.</summary>
    public void Refused(string path) =>
        answers[path] = (Environment.TickCount64, Task.FromResult(new Answer(HttpStatusCode.Forbidden, null)));

    /// <summary>Forgets everything, for a session that has ended or begun.</summary>
    public void Clear()
    {
        answers.Clear();
        inbox = null;
    }

    /// <summary>The unread count, shared by requests made at the same moment.</summary>
    internal async Task<InboxStatus> InboxAsync()
    {
        if (await RuledOutAsync(UnreadCount))
        {
            return default;
        }

        if (inbox is not { } known || (known.Status.IsCompleted && Older(known.Asked, InboxLife)))
        {
            inbox = known = (Environment.TickCount64, ReadInboxAsync());
        }

        return await known.Status;
    }

    private async Task<Answer> AnswerAsync(string path)
    {
        if (await RuledOutAsync(path))
        {
            return new(HttpStatusCode.Forbidden, null);
        }

        if (Fresh(path) is not { } answer)
        {
            answers[path] = (Environment.TickCount64, answer = AskAsync(path));
        }

        Answer result = await answer;
        if (result.Status is not (HttpStatusCode.OK or HttpStatusCode.Forbidden)
            && answers.TryGetValue(path, out var kept) && kept.Answer == answer)
        {
            answers.Remove(path);
        }

        return result;
    }

    private Task<Answer>? Fresh(string path) =>
        answers.TryGetValue(path, out var known) && !(known.Answer.IsCompleted && Older(known.Asked, AnswerLife)) ? known.Answer : null;

    // A session belongs to the platform, to one brokerage or to one insurer, and never to two of them.
    private async Task<bool> RuledOutAsync(string path)
    {
        var user = (await session.GetAuthenticationStateAsync()).User;
        (string?, string?) current = (user.FindFirst(SessionAuthenticationStateProvider.AuthLevelClaim)?.Value,
            user.FindFirst(SessionAuthenticationStateProvider.OrganizationClaim)?.Value);
        if (current != owner)
        {
            Clear();
            owner = current;
        }

        if (current.Item1 is not ("Password" or "Mfa"))
        {
            return false;
        }

        bool platform = path.StartsWith("api/platform/", StringComparison.Ordinal);
        if (platform || current.Item2 is null)
        {
            return platform != current.Item2 is null;
        }

        if (path == Cases)
        {
            return false;
        }

        Answer cases = await AnswerAsync(Cases);
        bool insurer = path.StartsWith("api/insurer/", StringComparison.Ordinal);
        return (cases.Status, cases.Code) switch
        {
            (HttpStatusCode.OK, _) or (HttpStatusCode.Forbidden, "permission_denied" or "mfa_required") => insurer,
            (HttpStatusCode.Forbidden, "tenant_context_unavailable") => !insurer,
            _ => false,
        };
    }

    private async Task<Answer> AskAsync(string path)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead);
            return new(response.StatusCode, response.StatusCode == HttpStatusCode.Forbidden
                ? (await AuthApi.ReadErrorAsync(response, CancellationToken.None)).Code : null);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, CancellationToken.None))
        {
            return new(HttpStatusCode.ServiceUnavailable, null);
        }
    }

    private async Task<InboxStatus> ReadInboxAsync()
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(UnreadCount);
            return response.StatusCode == HttpStatusCode.OK
                ? new(true, (await response.Content.ReadFromJsonAsync<Unread>())?.UnreadCount)
                : default;
        }
        catch (JsonException)
        {
            // The inbox answered; only the number is missing.
            return new(true, null);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, CancellationToken.None))
        {
            return default;
        }
    }

    private static bool Older(long asked, TimeSpan life) => Environment.TickCount64 - asked >= (long)life.TotalMilliseconds;

    private sealed record Answer(HttpStatusCode Status, string? Code);
}
