using System.Net;
using System.Text;
using InsuranceClaims.Client.Auth;
using Xunit;

namespace InsuranceClaims.Client.Tests;

/// <summary>Which areas are asked about, and how often. The server still authorizes every request.</summary>
public sealed class SessionAccessTests
{
    private const string Members = "api/members?pageSize=1";
    private const string InsurerMembers = "api/insurer/members?pageSize=1";
    private const string Platform = "api/platform/organizations";

    [Fact]
    public async Task ABrokerageSession_IsNotAskedAboutInsurersOrThePlatform_AndEachAreaIsAskedOnce()
    {
        Script server = new("Synthetic brokerage", ["/api/cases", "/api/members", "/api/insurer/members", "/api/platform/organizations"]);
        SessionAccess access = server.Access();

        bool[] first = await Task.WhenAll(access.CanReadAsync(Members), access.CanReadAsync(Members), access.CanReadAsync(SessionAccess.Cases));
        bool[] ruledOut = [await access.CanReadAsync(InsurerMembers), await access.CanReadAsync(Platform)];
        bool again = await access.CanReadAsync(Members);

        Assert.Equal([true, true, true], first);
        Assert.Equal([false, false], ruledOut);
        Assert.True(again);
        Assert.Equal(["/api/cases", "/api/members"], server.Asked.Order());
    }

    [Fact]
    public async Task ARefusalByRole_IsRemembered_AndStillMeansABrokerage()
    {
        Script server = new("Synthetic brokerage", ["/api/members"]) { Refusal = "permission_denied" };
        SessionAccess access = server.Access();

        Assert.True(await access.IsDeniedAsync(SessionAccess.Cases));
        Assert.True(await access.IsDeniedAsync(SessionAccess.Cases));
        Assert.True(await access.CanReadAsync(Members));
        Assert.True(await access.IsKnownDeniedAsync(InsurerMembers));
        Assert.Equal(["/api/cases", "/api/members"], server.Asked);
    }

    [Fact]
    public async Task AnInsurerSession_IsAskedOnlyAboutInsurerAreas()
    {
        Script server = new("Synthetic insurer", ["/api/insurer/members"]) { Refusal = "tenant_context_unavailable" };
        SessionAccess access = server.Access();

        Assert.True(await access.CanReadAsync(InsurerMembers));
        Assert.False(await access.CanReadAsync(Members));
        // Notices are addressed to the members of a brokerage.
        Assert.False((await access.InboxAsync()).Visible);
        Assert.Equal(["/api/cases", "/api/insurer/members"], server.Asked);
    }

    [Fact]
    public async Task APlatformSession_IsAskedOnlyAboutThePlatform()
    {
        Script server = new(null, ["/api/platform/organizations"]);
        SessionAccess access = server.Access();

        Assert.True(await access.CanReadAsync(Platform));
        Assert.True(await access.IsDeniedAsync(SessionAccess.Cases));
        Assert.False((await access.InboxAsync()).Visible);
        Assert.Equal(["/api/platform/organizations"], server.Asked);
    }

    [Fact]
    public async Task AFailure_IsNeitherARefusalNorRemembered_AndClearAsksAgain()
    {
        Script server = new("Synthetic brokerage", ["/api/cases"]) { Down = true };
        SessionAccess access = server.Access();

        Assert.False(await access.CanReadAsync(SessionAccess.Cases));
        Assert.False(await access.IsDeniedAsync(SessionAccess.Cases));
        server.Down = false;
        Assert.True(await access.CanReadAsync(SessionAccess.Cases));
        access.Clear();
        Assert.True(await access.CanReadAsync(SessionAccess.Cases));
        Assert.Equal(4, server.Asked.Count);
    }

    private sealed class Script(string? organization, string[] open) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];
        public string Refusal { get; init; } = "permission_denied";
        public bool Down { get; set; }

        public SessionAccess Access()
        {
            HttpClient http = new(this) { BaseAddress = new Uri("https://localhost/") };
            return new(http, new SessionAuthenticationStateProvider(new AuthApi(http)));
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            if (path == "/api/auth/session")
            {
                string name = organization is null ? "null" : $"\"{organization}\"";
                return Task.FromResult(Json(HttpStatusCode.OK, $$"""{"authLevel":"Mfa","organizationName":{{name}},"brand":null}"""));
            }

            Asked.Add(path);
            return Task.FromResult(Down ? Json(HttpStatusCode.ServiceUnavailable, "{}")
                : open.Contains(path) ? Json(HttpStatusCode.OK, """{"items":[]}""")
                : Json(HttpStatusCode.Forbidden, $$"""{"code":"{{Refusal}}"}"""));
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status)
        {
            Content = new StringContent(body, Encoding.UTF8, (int)status >= 400 ? "application/problem+json" : "application/json"),
        };
    }
}
