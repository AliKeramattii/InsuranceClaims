using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Requests that must be refused before any data access. The host has no database configured, so
/// no database server is needed.
/// </summary>
public sealed class TenantApiGateTests
{
    public static TheoryData<string, string> CaseOperations => new()
    {
        { "GET", "/api/cases" },
        { "GET", "/api/cases/summary" },
        { "GET", "/api/cases/registration-options" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/bodily-assessment/Offer" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/bodily-assessment/Approve" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/parties/22222222-2222-2222-2222-222222222222/representations/33333333-3333-3333-3333-333333333333" },
        { "POST", "/api/cases" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/history" },
        { "PUT", "/api/cases/11111111-1111-1111-1111-111111111111/accident-facts" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/register" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/attachments" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/attachments" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/attachments/22222222-2222-2222-2222-222222222222/content" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/parties" },
        { "PUT", "/api/cases/11111111-1111-1111-1111-111111111111/parties" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/insurance-policies" },
        { "PUT", "/api/cases/11111111-1111-1111-1111-111111111111/insurance-policies" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/review" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/duplicate-candidates" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/review/confirm" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/duplicate" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/document-requests" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/document-requests" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/document-requests/44444444-4444-4444-4444-444444444444" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/document-requests/44444444-4444-4444-4444-444444444444/cancel" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/assessment-offers" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/financial-reassessment-offers" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/financial-reassessment-assignments" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/claims" },
        { "POST", "/api/cases/11111111-1111-1111-1111-111111111111/claims" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/claims/22222222-2222-2222-2222-222222222222" },
        { "PUT", "/api/cases/11111111-1111-1111-1111-111111111111/claims/22222222-2222-2222-2222-222222222222" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/claims/22222222-2222-2222-2222-222222222222/referral-destination" },
        { "PUT", "/api/cases/11111111-1111-1111-1111-111111111111/claims/22222222-2222-2222-2222-222222222222/referral-destination" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/assessment" },
        { "GET", "/api/cases/11111111-1111-1111-1111-111111111111/assessment/status" },
        { "GET", "/api/assessment-offers/mine" },
        { "POST", "/api/assessment-offers/66666666-6666-6666-6666-666666666666/accept" },
        { "POST", "/api/assessment-offers/66666666-6666-6666-6666-666666666666/revoke" },
        { "GET", "/api/assignments/mine" },
        { "PUT", "/api/assignments/55555555-5555-5555-5555-555555555555/progress" },
        { "POST", "/api/assignments/55555555-5555-5555-5555-555555555555/revoke" },
        { "GET", "/api/assignments/55555555-5555-5555-5555-555555555555/report" },
        { "PUT", "/api/assignments/55555555-5555-5555-5555-555555555555/report" },
        { "POST", "/api/assignments/55555555-5555-5555-5555-555555555555/report/submit" },
        { "POST", "/api/assignments/55555555-5555-5555-5555-555555555555/report/versions/1/approve" },
        { "POST", "/api/assignments/55555555-5555-5555-5555-555555555555/report/request-correction" },
        { "GET", "/api/assignments/55555555-5555-5555-5555-555555555555/attachments" },
        { "POST", "/api/assignments/55555555-5555-5555-5555-555555555555/attachments" },
        { "GET", "/api/assignments/55555555-5555-5555-5555-555555555555/attachments/22222222-2222-2222-2222-222222222222/content" },
        { "GET", "/api/members" },
        { "POST", "/api/members" },
        { "GET", "/api/members/33333333-3333-3333-3333-333333333333" },
        { "PUT", "/api/members/33333333-3333-3333-3333-333333333333/roles" },
        { "POST", "/api/members/33333333-3333-3333-3333-333333333333/deactivate" },
    };

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(CaseOperations))]
    public async Task WithoutASession_Is401_EvenWhenTheClientNamesATenant(string method, string path)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient client = host.Anonymous();
        client.DefaultRequestHeaders.Add("X-Tenant-Id", Guid.NewGuid().ToString());

        using HttpResponseMessage response = await SendAsync(client, method, path);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "authentication_required");
    }

    [Theory]
    [MemberData(nameof(CaseOperations))]
    public async Task SessionWithoutAMembership_Is403(string method, string path)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient client = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), membershipId: null);

        using HttpResponseMessage response = await SendAsync(client, method, path);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "tenant_context_unavailable");
    }

    [Fact]
    public async Task WithoutASession_AMalformedBodyIsNotEvenRead()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient client = host.Anonymous();
        using StringContent body = new("{ not json", Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await client.PutAsync(
            "/api/cases/11111111-1111-1111-1111-111111111111/accident-facts", body, Cancel);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "authentication_required");
    }

    internal static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        JsonElement body = await ReadBodyAsync(response);
        Assert.Equal(code, body.GetProperty("code").GetString());
        await AssertUniformAsync(response);
    }

    /// <summary>
    /// The one shape of every error: these members, the two optional ones, and nothing that came from
    /// inside the application.
    /// </summary>
    internal static async Task AssertUniformAsync(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync(Cancel);
        JsonElement body = await ReadBodyAsync(response);
        string[] members = [.. body.EnumerateObject().Select(x => x.Name)];

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Empty(new[] { "type", "title", "status", "code", "traceId" }.Except(members));
        Assert.Empty(members.Except(["type", "title", "status", "code", "traceId", "errors", "memberships"]));
        Assert.Equal((int)response.StatusCode, body.GetProperty("status").GetInt32());
        Assert.Equal(
            "urn:insuranceclaims:problem:" + body.GetProperty("code").GetString(),
            body.GetProperty("type").GetString());
        Assert.NotEmpty(body.GetProperty("traceId").GetString()!);
        foreach (string leak in new[]
        {
            "Exception", "   at ", ".cs:line", "InsuranceClaims.Modules", "InsuranceClaims.Host",
            "SqlClient", "SELECT ", "Connection string",
        })
        {
            Assert.DoesNotContain(leak, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Can be called repeatedly on one response. Reading the content as a stream, as
    /// ReadFromJsonAsync does, closes that stream and makes the next such read fail.
    /// </summary>
    internal static async Task<JsonElement> ReadBodyAsync(HttpResponseMessage response) =>
        JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync(Cancel));

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path)
    {
        using HttpRequestMessage request = new(new HttpMethod(method), path);
        if (method is "PUT" or "POST")
        {
            request.Content = JsonContent.Create(new { manualAddress = "Synthetic address" });
        }

        return await client.SendAsync(request, Cancel);
    }
}
