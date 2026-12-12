using System.Net;
using Bunit;
using InsuranceClaims.Client.Resources;
using Xunit;

namespace InsuranceClaims.Client.Tests;

public sealed class CasePagesTests : ClientTestContext
{
    private static readonly Guid CaseId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly string CasePath = $"/api/cases/{CaseId}";
    private static readonly string FactsPath = $"{CasePath}/accident-facts";

    private static string Case(string state = "Draft", string kind = "collision") =>
        $$"""{"caseId":"{{CaseId}}","state":"{{state}}","createdAt":"2026-12-01T08:00:00+00:00","accidentKind":"{{kind}}","lossKind":"Financial","accidentOccurredAt":"2026-11-30T09:30:00+00:00","manualAddress":"Synthetic street 1"}""";

    private IRenderedComponent<Routes> Open(string address)
    {
        Server.SignedIn = true;
        Navigation.NavigateTo(address);
        return Render<Routes>();
    }

    [Fact]
    public void TheList_ShowsEachDraft_WithPersianDigits_AndALinkToIt()
    {
        Server.Answer("/api/cases", HttpStatusCode.OK, $$"""{"items":[{{Case()}}]}""");

        IRenderedComponent<Routes> page = Open("/cases");

        page.WaitForElement("table.table");
        Assert.Equal(UiText.CasesTableCaption, page.Find("caption").TextContent);
        Assert.Equal(UiText.StateDraft, page.Find("tbody tr td:nth-child(4)").TextContent.Trim());
        Assert.Equal($"/cases/{CaseId}", page.Find("tbody a").GetAttribute("href"));
        Assert.DoesNotMatch("[0-9]", page.Find("tbody tr").TextContent.Replace("collision", string.Empty));
    }

    [Fact]
    public void AnEmptyList_SaysSo_AndOffersToStartOne()
    {
        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[]}""");

        IRenderedComponent<Routes> page = Open("/cases");

        page.WaitForAssertion(() => Assert.Equal(UiText.CasesEmpty, page.Find(".state h2").TextContent));
        Assert.Equal("/cases/new", page.Find("a.button").GetAttribute("href"));
    }

    [Fact]
    public void AFailedList_ShowsTheMappedError_AndCanBeRetried()
    {
        Server.Answer("/api/cases", HttpStatusCode.Forbidden, ScriptedServer.Problem(403, "access_denied"));
        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[]}""");

        IRenderedComponent<Routes> page = Open("/cases");

        page.WaitForElement("[role=alert]");
        Assert.Contains(UiText.ForProblem("access_denied"), page.Markup);
        page.Find("#retry").Click();
        page.WaitForAssertion(() => Assert.Equal(UiText.CasesEmpty, page.Find(".state h2").TextContent));
    }

    [Fact]
    public void Creating_SendsOneIdempotencyKeyAndTheCsrfToken_ThenOpensTheDraft()
    {
        Server.Answer("/api/cases", HttpStatusCode.Created, Case(), eTag: "\"v1\"");
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        IRenderedComponent<Routes> page = Open("/cases/new");
        page.WaitForElement("#case-form");

        page.Find("#accident-kind").Input("collision");
        page.Find("#case-form").Submit();

        page.WaitForAssertion(() => Assert.Equal($"/cases/{CaseId}", Path));
        Sent post = Assert.Single(Server.Posts);
        Assert.Equal("synthetic-csrf", post.CsrfToken);
        Assert.Matches("^[A-Za-z0-9_-]{8,128}$", post.IdempotencyKey);
        Assert.Contains("\"accidentKind\":\"collision\"", post.Body);
    }

    [Fact]
    public void ARejectedField_IsNamedNextToItsInput_WithoutTheServersText()
    {
        Server.Answer(
            "/api/cases",
            HttpStatusCode.BadRequest,
            """{"type":"urn:insuranceclaims:problem:invalid_request","title":"t","status":400,"code":"invalid_request","errors":{"accidentKind":["server rule text"]}}""");
        IRenderedComponent<Routes> page = Open("/cases/new");
        page.WaitForElement("#case-form");

        page.Find("#accident-kind").Input("bad value");
        page.Find("#case-form").Submit();

        page.WaitForElement("#accident-kind-error");
        Assert.Equal(UiText.InvalidAccidentKind, page.Find("#accident-kind-error").TextContent);
        Assert.Equal("true", page.Find("#accident-kind").GetAttribute("aria-invalid"));
        Assert.Contains("accident-kind-error", page.Find("#accident-kind").GetAttribute("aria-describedby"));
        Assert.DoesNotContain("server rule text", page.Markup);
    }

    [Fact]
    public void Saving_SendsTheVersionItWasShown_AndAStaleAnswerOffersTheLatest()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(FactsPath, HttpStatusCode.PreconditionFailed, ScriptedServer.Problem(412, "stale_version"));
        Server.Answer(CasePath, HttpStatusCode.OK, Case(kind: "fire"), eTag: "\"v2\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#case-form");

        page.Find("#case-form").Submit();

        page.WaitForElement("#reload-latest");
        Sent put = Assert.Single(Server.Requests, x => x.Method == HttpMethod.Put);
        Assert.Equal("\"v1\"", put.IfMatch);
        Assert.Equal("synthetic-csrf", put.CsrfToken);
        page.Find("#reload-latest").Click();
        page.WaitForAssertion(() => Assert.Equal("fire", page.Find("#accident-kind").GetAttribute("value")));
    }

    [Fact]
    public void ASavedDraft_SaysSo()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(FactsPath, HttpStatusCode.OK, Case(kind: "fire"), eTag: "\"v2\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#case-form");

        page.Find("#case-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(UiText.CaseSaved, page.Find("[role=status] p").TextContent));
    }

    [Fact]
    public void AMissingCase_ShowsTheNotFoundState()
    {
        Server.Answer(CasePath, HttpStatusCode.NotFound, ScriptedServer.Problem(404, "resource_unavailable"));

        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForAssertion(() => Assert.Equal(UiText.NotFoundHeading, page.Find(".state h2").TextContent));
    }

    [Fact]
    public void AForbiddenCase_ShowsTheAccessDeniedState()
    {
        Server.Answer(CasePath, HttpStatusCode.Forbidden, ScriptedServer.Problem(403, "access_denied"));

        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForAssertion(() => Assert.Equal(UiText.AccessDeniedTitle, page.Find(".state h2").TextContent));
    }

    [Fact]
    public void ACaseThatIsNotADraft_CannotBeEdited()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(state: "Submitted"), eTag: "\"v1\"");

        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForElement("#case-form");
        Assert.All(page.FindAll("#case-form input, #case-form select, #case-form textarea"),
            x => Assert.True(x.HasAttribute("disabled")));
        Assert.Contains(UiText.CaseNotDraft, page.Markup);
        Assert.Empty(page.FindAll("#case-form button[type=submit]"));
    }

    private static readonly string RegisterPath = $"{CasePath}/register";

    [Fact]
    public void Registering_SavesTheFormFirst_ThenSendsTheNewVersion_AndLocksTheForm()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(FactsPath, HttpStatusCode.OK, Case(), eTag: "\"v2\"");
        Server.Answer(RegisterPath, HttpStatusCode.OK, Case(state: "Open"), eTag: "\"v3\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#register");

        page.Find("#register").Click();

        page.WaitForAssertion(() => Assert.Equal(UiText.CaseRegistered, page.Find("[role=status] p").TextContent));
        Sent put = Assert.Single(Server.Requests, x => x.Method == HttpMethod.Put);
        Sent post = Assert.Single(Server.Posts, x => x.Path == RegisterPath);
        Assert.Equal("\"v1\"", put.IfMatch);
        Assert.Equal("\"v2\"", post.IfMatch);
        Assert.Equal("synthetic-csrf", post.CsrfToken);
        Assert.Empty(page.FindAll("#register"));
        Assert.True(page.Find("#accident-kind").HasAttribute("disabled"));
    }

    [Fact]
    public void ARegistrationThatLacksFacts_NamesThemNextToTheirFields_AndKeepsTheDraft()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(FactsPath, HttpStatusCode.OK, Case(), eTag: "\"v2\"");
        Server.Answer(
            RegisterPath,
            HttpStatusCode.BadRequest,
            """{"type":"urn:insuranceclaims:problem:invalid_request","title":"t","status":400,"code":"invalid_request","errors":{"manualAddress":["Required to register."]}}""");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#register");

        page.Find("#register").Click();

        page.WaitForElement("#manual-address-error");
        Assert.Equal(UiText.FieldRequiredToRegister, page.Find("#manual-address-error").TextContent);
        Assert.Equal("true", page.Find("#manual-address").GetAttribute("aria-invalid"));
        Assert.NotEmpty(page.FindAll("#register"));
        Assert.DoesNotContain("Required to register", page.Markup);
    }
}
