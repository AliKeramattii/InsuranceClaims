using System.Buffers.Text;
using System.Security.Cryptography;
using InsuranceClaims.Modules.Iam.Contracts;

namespace InsuranceClaims.Modules.Iam.Authentication;

/// <summary>What the browser receives: an opaque reference and the question, never the answer.</summary>
internal sealed record CaptchaQuestion(string ChallengeId, string Question, DateTimeOffset ExpiresAt);

/// <summary>
/// The built-in CAPTCHA: the sum of two small random numbers, asked in words a screen reader can read
/// (ADR-261). It needs no other service. It is basic protection only: a program written for it can add too,
/// so the rate limits and lockouts behind it stay what they were.
/// Answers live in the memory of this process alone; another instance does not know them.
/// </summary>
internal sealed class SumCaptcha(TimeProvider clock) : ICaptchaVerifier
{
    /// <summary>Bounds the memory a flood can take. Past it the oldest question is given up first.</summary>
    internal const int Capacity = 20_000;

    private const int LargestNumber = 9;
    private const int MaxAnswerLength = 3;

    private readonly Lock gate = new();
    private readonly Dictionary<string, (int Answer, string Action, DateTimeOffset ExpiresAt)> open = new(StringComparer.Ordinal);
    private readonly Queue<(string Id, DateTimeOffset ExpiresAt)> issued = new();

    public bool IsConfigured => true;

    internal static bool IsAction(string? action) => action is "signin" or "fresh";

    internal CaptchaQuestion Issue(string action)
    {
        int first = RandomNumberGenerator.GetInt32(1, LargestNumber + 1);
        int second = RandomNumberGenerator.GetInt32(1, LargestNumber + 1);
        string id = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset expiresAt = now + AuthenticationPolicy.CaptchaLifetime;
        lock (gate)
        {
            while (issued.TryPeek(out var oldest) && (oldest.ExpiresAt <= now || issued.Count >= Capacity))
            {
                issued.Dequeue();
                open.Remove(oldest.Id);
            }

            open.Add(id, (first + second, action, expiresAt));
            issued.Enqueue((id, expiresAt));
        }

        return new(id, $"حاصل جمع {Persian(first)} و {Persian(second)} چند است؟", expiresAt);
    }

    /// <summary>An answer that names no action proves nothing.</summary>
    public Task<bool> VerifyAsync(string response, CancellationToken cancellationToken) => Task.FromResult(false);

    /// <param name="response">The reference, a dot, and what was typed.</param>
    public Task<bool> VerifyAsync(string response, string action, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(response);
        int dot = response.IndexOf('.');
        if (dot < 0)
        {
            return Task.FromResult(false);
        }

        (int Answer, string Action, DateTimeOffset ExpiresAt) challenge;
        lock (gate)
        {
            // Right or wrong, a question is answered once.
            if (!open.Remove(response[..dot], out challenge))
            {
                return Task.FromResult(false);
            }
        }

        return Task.FromResult(challenge.ExpiresAt > clock.GetUtcNow() && challenge.Action == action
            && Number(response.AsSpan(dot + 1).Trim()) == challenge.Answer);
    }

    private static char Persian(int digit) => (char)('۰' + digit);

    /// <summary>Latin, Persian and Arabic digits; null for anything else.</summary>
    private static int? Number(ReadOnlySpan<char> typed)
    {
        if (typed.Length is 0 or > MaxAnswerLength)
        {
            return null;
        }

        int number = 0;
        foreach (char c in typed)
        {
            int digit = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= '۰' and <= '۹' => c - '۰',
                >= '٠' and <= '٩' => c - '٠',
                _ => -1,
            };
            if (digit < 0)
            {
                return null;
            }

            number = (number * 10) + digit;
        }

        return number;
    }
}
