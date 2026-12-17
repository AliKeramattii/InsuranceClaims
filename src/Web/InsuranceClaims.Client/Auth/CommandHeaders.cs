using System.Net.Http.Headers;

namespace InsuranceClaims.Client.Auth;

/// <summary>Headers vary by OpenAPI operation. The caller keeps the command key and version across retries.</summary>
internal readonly record struct CommandHeaders(string? Version = null, string? IdempotencyKey = null, string? FreshCode = null)
{
    internal void Apply(HttpRequestMessage request)
    {
        if (Version is not null)
        {
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(Version));
        }

        if (IdempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", IdempotencyKey);
        }

        if (FreshCode is not null)
        {
            request.Headers.Add("X-Fresh-MFA-Code", FreshCode);
        }
    }

    internal static string? ReadVersion(HttpResponseMessage response) =>
        response.Headers.ETag is { IsWeak: false, Tag: not "*" } tag ? tag.ToString() : null;
}
