using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Bunit;
using InsuranceClaims.Client.Auth;
using InsuranceClaims.Client.Resources;
using InsuranceClaims.Client.Review;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Client.Tests;

public sealed class CaseReviewTests : ClientTestContext
{
    private const string CaseId = "11111111-2222-4333-8444-555555555555";
    private const string OriginalId = "22222222-2222-4222-8222-222222222222";
    private const string RequestId = "33333333-2222-4333-8444-555555555555";
    private const string CasePath = "/api/cases/" + CaseId;
    private const string DetailRoute = "/cases/review/" + CaseId;
    private const string ReviewPath = CasePath + "/review";
    private const string RequestsPath = CasePath + "/document-requests";
    private const string RequestPath = RequestsPath + "/" + RequestId;
    private const string EmptyItems = """{"items":[]}""";

    private static string Case(string state = "Open", string? readiness = null, string id = CaseId) =>
        JsonSerializer.Serialize(new
        {
            caseId = id,
            state,
            createdAt = "2026-12-01T08:00:00+00:00",
            accidentKind = "TwoVehicle",
            lossKind = "Financial",
            accidentOccurredAt = "2026-11-30T09:30:00+00:00",
            manualAddress = "نشانی نمونه",
            vehicles = new[] { new { vehicleModel = "خودروی نمونه" } },
            reviewReadiness = readiness,
        });

    private static string Review(string readiness, CaseReviewPermissions? permissions = null) =>
        JsonSerializer.Serialize(new
        {
            caseId = CaseId,
            reviewReadiness = readiness,
            note = "یادداشت بررسی",
            permissions,
        }, JsonSerializerOptions.Web);

    private static string Document(string state = "Open") =>
        $$"""{"requestId":"{{RequestId}}","state":"{{state}}","createdAt":"2026-12-01T08:00:00Z","items":[{"itemId":"44444444-2222-4333-8444-555555555555","description":"عکس خودرو"}]}""";

    [Fact]
    public void QueueAppliesOnlyContractFiltersAndRetainsOnlyMatchingServerFacts()
    {
        Server.Answer("/api/cases", HttpStatusCode.OK, Items(Case(), Case("Closed", id: OriginalId)));
        Server.Answer("/api/cases", HttpStatusCode.OK, Items(Case(), Case(readiness: "Ready", id: OriginalId)));
        IRenderedComponent<Routes> page = Open("/cases/review");

        page.WaitForElement($"tbody a[href='{DetailRoute[1..]}']");
        Assert.Single(page.FindAll("tbody tr"));
        Assert.Contains("وضعیت بررسی در دسترس نیست", page.Find("tbody").TextContent);

        page.Find("#review-readiness").Change("Ready");
        page.Find("form").Submit();
        page.WaitForElement($"tbody a[href='cases/review/{OriginalId}']");
        Assert.Single(page.FindAll("tbody tr"));
        Assert.Contains("آمادهٔ ارزیابی", page.Find("tbody").TextContent);
        Assert.Contains("وضعیت آمادگی از سرور دریافت نشد", page.Markup);
        Assert.Equal(["?state=Open", "?state=Open&reviewReadiness=Ready"],
            Server.Requests.Where(x => x.Path == "/api/cases").Select(x => x.Query));
    }

    [Fact]
    public async Task TheQueueAnnouncesLoadingThenShowsTheEmptyState()
    {
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Server.WaitForCaseListResponse = release.Task;
        Server.Answer("/api/cases", HttpStatusCode.OK, EmptyItems);
        IRenderedComponent<Routes> page = Open("/cases/review");

        Assert.Contains(UiText.Loading, page.WaitForElement(".skeleton-page[role=status]").TextContent);
        Assert.Empty(page.FindAll("table"));
        release.SetResult();
        await page.WaitForAssertionAsync(() => Assert.Contains("پرونده‌ای در نتیجهٔ فعلی نیست", page.Markup));
    }

    [Fact]
    public void TheQueueReportsAnApiErrorAndCanRetry()
    {
        Server.Answer("/api/cases", HttpStatusCode.ServiceUnavailable, ScriptedServer.Problem(503, "network"));
        Server.Answer("/api/cases", HttpStatusCode.OK, EmptyItems);
        IRenderedComponent<Routes> page = Open("/cases/review");

        Assert.Contains(UiText.ForProblem("network"), page.WaitForElement("[role=alert]").TextContent);
        page.FindAll("button").Single(button => button.TextContent.Trim() == UiText.Retry).Click();
        page.WaitForAssertion(() => Assert.Contains("پرونده‌ای در نتیجهٔ فعلی نیست", page.Markup));
    }

    [Theory]
    [InlineData("Assessor", false)]
    [InlineData("Operator", true)]
    [InlineData(null, true)]
    public void TheCaseListShowsReviewNavigationAfterCaseReadAndRespectsKnownRoles(string? role, bool visible)
    {
        Server.Answer("/api/cases", HttpStatusCode.OK, EmptyItems);
        IRenderedComponent<Routes> page = Open("/cases", role);

        page.WaitForElement(".toolbar a[href='cases/new']");
        Assert.Equal(visible, page.FindAll(".toolbar a[href='cases/review']").Count > 0);
    }

    [Theory]
    [InlineData("/cases/review", "/api/cases")]
    [InlineData(DetailRoute, CasePath)]
    public void UnauthorizedApiResponsesReturnToSignIn(string route, string endpoint)
    {
        Server.Answer("/api/auth/session", HttpStatusCode.OK, """{"authLevel":"Mfa"}""");
        Server.Answer(endpoint, HttpStatusCode.Unauthorized, ScriptedServer.Problem(401, "authentication_required"));
        IRenderedComponent<Routes> page = Open(route, signedIn: false);

        page.WaitForAssertion(() => Assert.Equal("/sign-in?returnUrl=" + Uri.EscapeDataString(route), Path));
    }

    [Theory]
    [InlineData("/cases/review", "/api/cases")]
    [InlineData(DetailRoute, CasePath)]
    public void ForbiddenApiResponsesDoNotDisplayDataOrTrySecondaryReads(string route, string endpoint)
    {
        Server.Answer(endpoint, HttpStatusCode.Forbidden, ScriptedServer.Problem(403, "access_denied"));
        IRenderedComponent<Routes> page = Open(route);

        Assert.Contains(UiText.AccessDenied, page.WaitForElement("[role=alert]").TextContent);
        Assert.Equal(route, Path);
        Assert.Empty(page.FindAll("table"));
        Assert.Single(Server.Requests, x => x.Path.StartsWith("/api/cases", StringComparison.Ordinal));
    }

    [Fact]
    public void DetailsShowTheCaseAndFilesWhenTheNewEndpointsAreUnavailable()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"case-v1\"");
        Server.Answer(CasePath + "/attachments", HttpStatusCode.OK, EmptyItems);
        foreach (string endpoint in new[] { "parties", "insurance-policies", "duplicate-candidates", "review", "document-requests" })
        {
            Server.Answer(CasePath + "/" + endpoint, HttpStatusCode.NotFound);
        }
        IRenderedComponent<Routes> page = Open(DetailRoute, "Operator");

        page.WaitForElement("#docs-empty");
        page.WaitForAssertion(() => Assert.Equal(5, page.FindAll(".documents [role=status]").Count(
            element => element.TextContent.Contains("در نسخهٔ فعلی سرویس", StringComparison.Ordinal))));
        Assert.Contains("نشانی نمونه", page.Markup);
        Assert.Contains("خودروی نمونه", page.Markup);
        Assert.Empty(page.FindAll("#confirm-review-form, #upload-form, #review-new-doc-request"));
    }

    [Theory]
    [InlineData("Open", "NotConfirmed", true, false, true, true, false, true)]
    [InlineData("Open", "NotConfirmed", false, true, true, false, true, true)]
    [InlineData("Open", "NotConfirmed", false, false, false, false, false, false)]
    [InlineData("Closed", "NotConfirmed", true, true, true, false, false, false)]
    [InlineData("Open", "Ready", true, false, true, false, false, true)]
    public void ActionsRequireTheServerPermissionsAndState(
        string state, string readiness, bool allowConfirm, bool allowDuplicate, bool allowDocuments,
        bool confirm, bool duplicate, bool documents)
    {
        AnswerCase(state, readiness, permissions: new(true, allowConfirm, allowDuplicate, allowDocuments));
        IRenderedComponent<Routes> page = Open(DetailRoute);

        page.WaitForAssertion(() => Assert.Contains("طرف نمونه", page.Markup));
        Assert.Contains("بیمه‌گر نمونه", page.Markup);
        Assert.Contains("یادداشت بررسی", page.Markup);
        Assert.Contains("/attachments/55555555-2222-4333-8444-555555555555/content", page.Markup);
        Assert.Equal(confirm, page.FindAll("#confirm-review-form").Count > 0);
        Assert.Equal(duplicate, page.FindAll("#review-duplicate-form").Count > 0);
        Assert.Equal(documents, page.FindAll("#review-new-doc-request").Count > 0);
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "review_already_confirmed")]
    [InlineData(HttpStatusCode.PreconditionFailed, "stale_version")]
    public void ConfirmUsesTheReviewVersionAndRequiresRefreshAfterConflict(HttpStatusCode status, string code)
    {
        AnswerCase();
        Server.Answer(ReviewPath + "/confirm", status, ScriptedServer.Problem((int)status, code));
        IRenderedComponent<Routes> page = Open(DetailRoute, "Operator");

        page.WaitForElement("#confirm-review-form").Submit();
        page.WaitForElement("#review-reload");
        Assert.Empty(page.FindAll("#confirm-review-form"));
        Sent post = Assert.Single(Server.Posts);
        Assert.Equal(ReviewPath + "/confirm", post.Path);
        Assert.Equal("\"review-v1\"", post.IfMatch);
        Assert.Equal("synthetic-csrf", post.CsrfToken);
        Assert.Equal("{}", post.Body);
    }

    [Fact]
    public void ConfirmShowsSuccessAndReloadsTheServerReadiness()
    {
        AnswerCase();
        AnswerCase(readiness: "Ready");
        Server.Answer(ReviewPath + "/confirm", HttpStatusCode.OK, Review("Ready"), eTag: "\"review-v2\"");
        IRenderedComponent<Routes> page = Open(DetailRoute, "Operator");

        page.WaitForElement("#confirm-review-form").Submit();
        page.WaitForAssertion(() => Assert.Contains("آمادهٔ ارزیابی", page.Markup));
        Assert.Contains("آمادگی پرونده برای ارزیابی تأیید شد", page.Markup);
        Assert.Empty(page.FindAll("#confirm-review-form"));
        Assert.Single(Server.Posts);
    }

    [Theory]
    [InlineData("parties", "review-parties", "review-party-form", "\"party-v1\"", "\"partyId\"", "66666666-2222-4333-8444-555555555555")]
    [InlineData("insurance-policies", "review-policies", "review-policy-form", "\"policy-v1\"", "\"coverage\"", "ThirdParty")]
    public void ReplacementSendsTheLoadedSectionTagAndTheWholeContractList(
        string endpoint, string section, string form, string tag, string field, string value)
    {
        AnswerCase();
        Server.Answer(CasePath + "/" + endpoint, HttpStatusCode.PreconditionFailed, ScriptedServer.Problem(412, "stale_version"));
        IRenderedComponent<Routes> page = Open(DetailRoute, "Operator");

        page.WaitForElement($"section[aria-labelledby={section}] button").Click();
        page.Find($"#{form}").Submit();
        page.WaitForElement("#review-reload");

        Sent put = Assert.Single(Server.Requests, request => request.Method == HttpMethod.Put);
        Assert.Equal(CasePath + "/" + endpoint, put.Path);
        Assert.Equal(tag, put.IfMatch);
        Assert.Equal("synthetic-csrf", put.CsrfToken);
        Assert.Contains(field, put.Body);
        Assert.Contains(value, put.Body);
    }

    [Fact]
    public void DuplicateRejectsTheCurrentCaseAndSendsOnlyAnExplicitlyConfirmedChoice()
    {
        AnswerCase();
        Server.Answer(CasePath + "/duplicate", HttpStatusCode.Conflict, ScriptedServer.Problem(409, "duplicate_target_unavailable"));
        IRenderedComponent<Routes> page = Open(DetailRoute, "Broker");

        page.WaitForElement("#review-original").Change(CaseId);
        page.Find("#review-duplicate-reason").Change("بررسی کارگزار");
        page.Find("#review-duplicate-ack").Change(true);
        page.Find("#review-duplicate-form").Submit();
        Assert.Empty(Server.Posts);

        page.Find("#review-original").Change(OriginalId);
        page.Find("#review-duplicate-form").Submit();
        page.WaitForElement("#review-reload");
        Sent request = Assert.Single(Server.Posts);
        Assert.Equal("\"case-v1\"", request.IfMatch);
        Assert.Contains(OriginalId, request.Body);
        Assert.Contains("duplicate", request.Path);
    }

    [Fact]
    public void DocumentCreationRejectsBlankInputAndReusesTheKeyOnlyUntilSuccess()
    {
        AnswerCase();
        Server.Answer(RequestsPath, HttpStatusCode.ServiceUnavailable, ScriptedServer.Problem(503, "network"));
        Server.Answer(RequestsPath, HttpStatusCode.Created, Document(), eTag: "\"request-v1\"");
        Server.Answer(RequestsPath, HttpStatusCode.Created, Document(), eTag: "\"request-v2\"");
        IRenderedComponent<Routes> page = Open(DetailRoute, "Operator");

        page.WaitForElement("#review-new-doc-request").Submit();
        Assert.Empty(Server.Posts);
        page.Find("#review-new-doc-request textarea").Change("عکس خودرو");
        page.Find("#review-new-doc-request").Submit();
        page.WaitForAssertion(() => Assert.Contains(UiText.ForProblem("network"), page.Markup));

        page.Find("#review-new-doc-request").Submit();
        page.WaitForAssertion(() => Assert.Contains("درخواست تکمیل مدارک ثبت شد", page.Markup));
        page.Find("#review-new-doc-request textarea").Change("عکس خودرو");
        page.Find("#review-new-doc-request").Submit();

        Sent[] posts = Server.Posts.ToArray();
        Assert.Equal(3, posts.Length);
        Assert.All(posts, post => Assert.NotNull(post.IdempotencyKey));
        Assert.Equal(posts[0].IdempotencyKey, posts[1].IdempotencyKey);
        Assert.NotEqual(posts[1].IdempotencyKey, posts[2].IdempotencyKey);
        Assert.All(posts, post => Assert.Equal("synthetic-csrf", post.CsrfToken));
    }

    [Fact]
    public async Task DocumentCreationDoesNotPostAgainWhileTheFirstRequestIsPending()
    {
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Server.WaitForPostResponse = release.Task;
        AnswerCase();
        Server.Answer(RequestsPath, HttpStatusCode.Created, Document());
        IRenderedComponent<Routes> page = Open(DetailRoute, "Operator");

        page.WaitForElement("#review-new-doc-request textarea").Change("عکس خودرو");
        var first = page.Find("#review-new-doc-request").TriggerEventAsync("onsubmit", EventArgs.Empty);
        await page.WaitForAssertionAsync(() => Assert.Single(Server.Posts));
        Assert.True(page.Find("#review-new-doc-request button[type=submit]").HasAttribute("disabled"));
        await page.Find("#review-new-doc-request").TriggerEventAsync("onsubmit", EventArgs.Empty);
        release.SetResult();
        await first;
        Assert.Single(Server.Posts);
    }

    [Fact]
    public void CancelUsesTheRequestVersionRatherThanTheCaseVersion()
    {
        AnswerCase(documentRequests: Items(Document()));
        Server.Answer(RequestPath, HttpStatusCode.OK, Document(), eTag: "\"request-v4\"");
        Server.Answer(RequestPath + "/cancel", HttpStatusCode.OK, Document("Cancelled"), eTag: "\"request-v5\"");
        IRenderedComponent<Routes> page = Open(DetailRoute, "Broker");

        page.WaitForElement("section[aria-labelledby=review-document-requests] li button").Click();
        page.WaitForElement("#review-cancel-reason").Change("دیگر لازم نیست");
        page.Find("#review-cancel-doc-request").Submit();
        page.WaitForAssertion(() => Assert.Contains("درخواست مدرک لغو شد", page.Markup));

        Sent post = Assert.Single(Server.Posts);
        Assert.Equal(RequestPath + "/cancel", post.Path);
        Assert.Equal("\"request-v4\"", post.IfMatch);
        Assert.Empty(page.FindAll("#review-cancel-doc-request"));
    }

    private static string Items(params string[] values) => "{\"items\":[" + string.Join(',', values) + "]}";

    private void AnswerCase(string state = "Open", string readiness = "NotConfirmed", string documentRequests = EmptyItems,
        CaseReviewPermissions? permissions = null)
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(state), eTag: "\"case-v1\"");
        Server.Answer(CasePath + "/attachments", HttpStatusCode.OK,
            """{"items":[{"attachmentId":"55555555-2222-4333-8444-555555555555","fileName":"photo.pdf","state":"Available","createdAt":"2026-12-01T08:00:00Z"}]}""");
        Server.Answer(CasePath + "/parties", HttpStatusCode.OK,
            """{"parties":[{"partyId":"66666666-2222-4333-8444-555555555555","fullName":"طرف نمونه","side":"InjuredParty","roles":["Driver"],"vehiclePosition":1}]}""", eTag: "\"party-v1\"");
        Server.Answer(CasePath + "/insurance-policies", HttpStatusCode.OK,
            """{"policies":[{"insurerName":"بیمه‌گر نمونه","side":"AtFaultParty","coverage":"ThirdParty","validFrom":"2026-01-01"}]}""", eTag: "\"policy-v1\"");
        Server.Answer(CasePath + "/duplicate-candidates", HttpStatusCode.OK,
            $$"""{"items":[{"caseId":"{{OriginalId}}","state":"Open","createdAt":"2026-12-01T08:00:00Z","matchedOn":["AccidentTime"]}]}""");
        Server.Answer(ReviewPath, HttpStatusCode.OK, Review(readiness, permissions ?? new(true, true, true, true)),
            eTag: "\"review-v1\"");
        Server.Answer(RequestsPath, HttpStatusCode.OK, documentRequests);
    }

    private IRenderedComponent<Routes> Open(string address, string? role = null, bool signedIn = true)
    {
        Server.SignedIn = signedIn;
        if (role is not null)
        {
            Services.AddScoped<AuthenticationStateProvider>(services =>
                new RoleSession(services.GetRequiredService<SessionAuthenticationStateProvider>(), role));
        }
        Navigation.NavigateTo(address);
        return Render<Routes>();
    }

    private sealed class RoleSession(SessionAuthenticationStateProvider session, string role) : AuthenticationStateProvider
    {
        public override async Task<AuthenticationState> GetAuthenticationStateAsync()
        {
            AuthenticationState current = await session.GetAuthenticationStateAsync();
            ClaimsPrincipal principal = new(current.User);
            if (principal.Identity?.IsAuthenticated == true)
            {
                principal.AddIdentity(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "TestRole"));
            }
            return new AuthenticationState(principal);
        }
    }
}
