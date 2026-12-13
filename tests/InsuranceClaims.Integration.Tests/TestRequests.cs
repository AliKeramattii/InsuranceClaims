using System.Net.Http.Json;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The two requests that need a header of their own.</summary>
internal static class TestRequests
{
    internal static Task<HttpResponseMessage> PutIfMatchAsync(
        this HttpClient client, string path, object body, params string[] ifMatch) =>
        client.SendWithHeaderAsync(HttpMethod.Put, path, body, "If-Match", ifMatch);

    internal static Task<HttpResponseMessage> PostIfMatchAsync(
        this HttpClient client, string path, params string[] ifMatch) =>
        client.SendWithHeaderAsync(HttpMethod.Post, path, new { }, "If-Match", ifMatch);

    internal static Task<HttpResponseMessage> PostWithHeaderIfMatchAsync(
        this HttpClient client, string path, object body, params string[] ifMatch) =>
        client.SendWithHeaderAsync(HttpMethod.Post, path, body, "If-Match", ifMatch);

    internal static Task<HttpResponseMessage> PostWithKeyAsync(
        this HttpClient client, string path, object body, params string[] idempotencyKey) =>
        client.SendWithHeaderAsync(HttpMethod.Post, path, body, "Idempotency-Key", idempotencyKey);

    private static async Task<HttpResponseMessage> SendWithHeaderAsync(
        this HttpClient client, HttpMethod method, string path, object body, string header, string[] values)
    {
        using HttpRequestMessage request = new(method, path) { Content = JsonContent.Create(body) };
        foreach (string value in values)
        {
            // Without validation, so that a test can also send a malformed one.
            Assert.True(request.Headers.TryAddWithoutValidation(header, value));
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
