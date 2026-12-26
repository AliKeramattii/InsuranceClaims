using System.Net;
using System.Text.Json;
using Bunit;
using InsuranceClaims.Client.Resources;
using Microsoft.AspNetCore.Components.Forms;
using Xunit;

namespace InsuranceClaims.Client.Tests;

public sealed class CasePagesTests : ClientTestContext
{
    private static readonly Guid CaseId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly string CasePath = $"/api/cases/{CaseId}";
    private static readonly string FactsPath = $"{CasePath}/accident-facts";

    private static string Case(string state = "Draft", string kind = "collision") =>
        $$"""{"caseId":"{{CaseId}}","state":"{{state}}","createdAt":"2026-12-01T08:00:00+00:00","accidentKind":"{{kind}}","lossKind":"Financial","accidentOccurredAt":"2026-11-30T09:30:00+00:00","manualAddress":"Synthetic street 1"}""";

    private static void Choose(IRenderedComponent<Routes> page, string question, string answer) =>
        page.WaitForElement($"#{question} input[value='{answer}']").Change(answer);

    private static string? ReadyState(IRenderedComponent<Routes> page, string field) =>
        page.Find($".ready-item[data-field='{field}']").GetAttribute("data-done");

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
        Assert.Equal(UiText.StateDraft, page.Find("tbody tr td:nth-child(5)").TextContent.Trim());
        Assert.Equal($"cases/{CaseId}", page.Find("tbody a").GetAttribute("href"));
        Assert.DoesNotMatch("[0-9]", page.Find("tbody tr td:nth-child(2)").TextContent);
    }

    [Fact]
    public void AnEmptyList_SaysSo_AndOffersToStartOne()
    {
        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[]}""");

        IRenderedComponent<Routes> page = Open("/cases");

        page.WaitForAssertion(() => Assert.Equal(UiText.CasesEmpty, page.Find(".state h2").TextContent));
        Assert.Equal("cases/new", page.Find("a.button").GetAttribute("href"));
    }

    [Fact]
    public void ListSendsJalaliDateFiltersAndFollowsTheServerOffset()
    {
        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[]}""");
        Server.Answer("/api/cases", HttpStatusCode.OK, $$"""{"items":[{{Case()}}],"nextOffset":17}""");
        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[]}""");
        IRenderedComponent<Routes> page = Open("/cases");

        page.WaitForElement(".state");
        page.Find("#cases-from").Change("۱۴۰۵/۰۱/۰۱");
        page.Find("#cases-before").Change("۱۴۰۵/۰۱/۰۲");
        page.Find("#case-reference").Change(CaseId.ToString());
        page.Find(".case-filters").Submit();
        page.WaitForElement("#case-next").Click();

        page.WaitForAssertion(() => Assert.Equal(
            ["?limit=15", $"?reference={CaseId}&createdFrom=2026-03-21&createdBefore=2026-03-22&limit=15",
                $"?reference={CaseId}&createdFrom=2026-03-21&createdBefore=2026-03-22&offset=17&limit=15"],
            Server.Requests.Where(x => x.Path == "/api/cases").Select(x => x.Query)));
    }

    [Fact]
    public void TheList_SaysHowManyThereAre_AndOnWhichPage()
    {
        Server.Answer("/api/cases", HttpStatusCode.OK, $$"""{"items":[{{Case()}}],"nextOffset":15,"total":31}""");
        Server.Answer("/api/cases", HttpStatusCode.OK, $$"""{"items":[{{Case()}}],"nextOffset":30,"total":31}""");
        Server.Answer("/api/cases", HttpStatusCode.OK, $$"""{"items":[{{Case()}}],"total":1}""");
        IRenderedComponent<Routes> page = Open("/cases");

        Assert.Equal("۳۱ پرونده، ردیف ۱ تا ۱", Words(page.WaitForElement(".list-count").TextContent));
        Assert.Equal("صفحهٔ ۱ از ۳", page.Find(".pager-position").TextContent);
        page.Find("#case-next").Click();
        page.WaitForAssertion(() => Assert.Equal("صفحهٔ ۲ از ۳", page.Find(".pager-position").TextContent));
        Assert.Contains("ردیف ۱۶ تا ۱۶", Words(page.Find(".list-count").TextContent));

        page.Find("#review-state").Change("Open");
        page.Find(".case-filters").Submit();
        page.WaitForAssertion(() => Assert.Equal("۱ پرونده با این فیلترها", Words(page.Find(".list-count").TextContent)));
        Assert.Empty(page.FindAll(".pager"));

        static string Words(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Replace(" ،", "،", StringComparison.Ordinal);
    }

    [Fact]
    public void AFilterThatFindsNothing_SaysSo_AndCanBeCleared()
    {
        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[]}""");
        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[]}""");
        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[]}""");
        IRenderedComponent<Routes> page = Open("/cases");
        page.WaitForElement(".state");

        page.Find("#review-state").Change("Closed");
        page.Find(".case-filters").Submit();

        page.WaitForAssertion(() => Assert.Equal("پرونده‌ای با این فیلترها پیدا نشد", page.Find(".state h2").TextContent));
        page.Find(".state button").Click();
        page.WaitForAssertion(() => Assert.Equal(UiText.CasesEmpty, page.Find(".state h2").TextContent));
        Assert.Equal(["?limit=15", "?state=Closed&limit=15", "?limit=15"],
            Server.Requests.Where(x => x.Path == "/api/cases").Select(x => x.Query));
    }

    [Fact]
    public void ListRejectsInvalidSearchBeforeCallingTheServer()
    {
        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[]}""");
        IRenderedComponent<Routes> page = Open("/cases");

        page.WaitForElement(".state");
        page.Find("#case-reference").Change("ناقص");
        page.Find(".case-filters").Submit();

        Assert.Equal("true", page.Find("#case-reference").GetAttribute("aria-invalid"));
        Assert.Single(Server.Requests, x => x.Path == "/api/cases");
    }

    [Fact]
    public void OpenCaseCanBeCorrectedOnlyUsingTheGrantedActionAndCurrentVersion()
    {
        string open = Case("Open").Replace("\"state\":\"Open\"", "\"state\":\"Open\",\"reviewReadiness\":\"NotConfirmed\"");
        Server.Answer(CasePath, HttpStatusCode.OK, open, eTag: "\"v1\"");
        Server.Answer($"{CasePath}/review", HttpStatusCode.OK,
            """{"reviewReadiness":"NotConfirmed","permissions":{"correctRegistration":true}}""");
        Server.Answer($"{CasePath}/registration-facts", HttpStatusCode.OK, open, eTag: "\"v2\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForElement("#case-correct-facts").Click();
        page.Find("#manual-address").Input("نشانی دستی اصلاح‌شده");
        page.Find("#case-form").Submit();

        page.WaitForElement("#case-correct-facts");
        Sent put = Assert.Single(Server.Requests, request => request.Method == HttpMethod.Put);
        Assert.Equal($"{CasePath}/registration-facts", put.Path);
        Assert.Equal("\"v1\"", put.IfMatch);
        using JsonDocument body = JsonDocument.Parse(put.Body);
        Assert.Equal("نشانی دستی اصلاح‌شده", body.RootElement.GetProperty("manualAddress").GetString());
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

        Choose(page, "accident-kind", "SingleVehicle");
        page.Find("#case-form").Submit();

        page.WaitForAssertion(() => Assert.Equal($"/cases/{CaseId}", Path));
        page.WaitForAssertion(() => Assert.Equal(UiText.CaseCreated, page.Find("[role=status] p").TextContent));
        Sent post = Assert.Single(Server.Posts);
        Assert.Equal("synthetic-csrf", post.CsrfToken);
        Assert.Matches("^[A-Za-z0-9_-]{8,128}$", post.IdempotencyKey);
        Assert.Contains("\"accidentKind\":\"SingleVehicle\"", post.Body);
    }

    [Fact]
    public async Task CreatingAgainAfterSuccess_SendsANewIdempotencyKeyForTheSameFacts()
    {
        const string secondId = "11111111-2222-3333-4444-666666666666";
        string secondCase = Case().Replace(CaseId.ToString(), secondId, StringComparison.Ordinal);
        Server.Answer("/api/cases", HttpStatusCode.Created, Case(), eTag: "\"v1\"");
        Server.Answer("/api/cases", HttpStatusCode.Created, secondCase, eTag: "\"v2\"");
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(AttachmentsPath, HttpStatusCode.OK, """{"items":[]}""");
        Server.Answer($"/api/cases/{secondId}", HttpStatusCode.OK, secondCase, eTag: "\"v2\"");
        Server.Answer($"/api/cases/{secondId}/attachments", HttpStatusCode.OK, """{"items":[]}""");
        IRenderedComponent<Routes> page = Open("/cases/new");

        Choose(page, "accident-kind", "SingleVehicle");
        page.Find("#case-form").Submit();
        page.WaitForAssertion(() => Assert.Equal($"/cases/{CaseId}", Path));

        await page.InvokeAsync(() => Navigation.NavigateTo("/cases/new"));
        Choose(page, "accident-kind", "SingleVehicle");
        page.Find("#case-form").Submit();
        page.WaitForAssertion(() => Assert.Equal($"/cases/{secondId}", Path));

        Sent[] posts = Server.Posts.ToArray();
        Assert.Equal(2, posts.Length);
        Assert.Equal(posts[0].Body, posts[1].Body);
        Assert.NotEqual(posts[0].IdempotencyKey, posts[1].IdempotencyKey);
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

        Choose(page, "accident-kind", "SingleVehicle");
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
        page.WaitForAssertion(() => Assert.True(page.Find("#accident-kind input[value='fire']").HasAttribute("checked")));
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

        Assert.Contains("Synthetic street 1", page.WaitForElement("#case-facts").TextContent);
        Assert.Empty(page.FindAll("#case-form, #case-facts :is(input, select, textarea, button)"));
        Assert.Contains("اطلاعات ثبت‌شده در این وضعیت فقط خواندنی است", page.Markup);
    }

    private static readonly string RegisterPath = $"{CasePath}/register";

    [Fact]
    public void Registering_SavesTheFormFirst_ThenSendsTheNewVersion_AndLocksTheForm()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(FactsPath, HttpStatusCode.OK, Case(), eTag: "\"v2\"");
        Server.Answer(RegisterPath, HttpStatusCode.OK, Case(state: "Open"), eTag: "\"v3\"");
        Server.Answer(AttachmentsPath, HttpStatusCode.OK, """{"items":[]}""");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#register");

        page.Find("#register").Click();

        page.WaitForAssertion(() => Assert.Equal(UiText.CaseRegistered, page.Find("[role=status] p").TextContent));
        Sent put = Assert.Single(Server.Requests, x => x.Method == HttpMethod.Put);
        Sent post = Assert.Single(Server.Posts, x => x.Path == RegisterPath);
        Assert.Equal("\"v1\"", put.IfMatch);
        Assert.Equal("\"v2\"", post.IfMatch);
        Assert.Equal("synthetic-csrf", post.CsrfToken);
        Assert.Empty(page.FindAll("#register, #case-form"));
        Assert.NotNull(page.Find("#case-facts"));
        // The next steps are one press away, and the message stays behind with the section it was about.
        page.Find("#next-documents").Click();
        page.WaitForElement("#upload-form");
        Assert.Equal("true", page.Find("#case-tab-documents").GetAttribute("aria-pressed"));
        Assert.DoesNotContain(UiText.CaseRegistered, page.Markup);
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
        // One message about the fields, and no second one that would take the keyboard from the first of them.
        Assert.Single(page.FindAll("[role=alert]"));
    }
    [Fact]
    public void TheMobileAndTheVehicles_AreSentAsAsciiDigitsAndModels_AndCanBeAddedAndRemoved()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(FactsPath, HttpStatusCode.OK, Case(), eTag: "\"v2\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#add-vehicle");

        page.Find("#add-vehicle").Click();
        page.Find("#vehicle-0").Input("Model A");
        page.Find("#vehicle-1").Input("Model B");
        page.FindAll(".vehicle-row button")[1].Click();
        page.Find("#registrant-mobile").Input("\u06F0\u06F9\u06F1\u06F2\u06F0\u06F0\u06F0\u06F0\u06F0\u06F0\u06F0");
        page.Find("#case-form").Submit();

        page.WaitForAssertion(() => Assert.Contains(Server.Requests, x => x.Method == HttpMethod.Put));
        Sent put = Assert.Single(Server.Requests, x => x.Method == HttpMethod.Put);
        Assert.Contains("\"registrantMobile\":\"09120000000\"", put.Body);
        Assert.Contains("\"vehicles\":[{\"vehicleModel\":\"Model A\"}]", put.Body);
    }

    [Fact]
    public void ARegistrationWithoutAVehicle_NamesTheVehiclesAndTheMobile()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(FactsPath, HttpStatusCode.OK, Case(), eTag: "\"v2\"");
        Server.Answer(
            RegisterPath,
            HttpStatusCode.BadRequest,
            """{"type":"urn:insuranceclaims:problem:invalid_request","title":"t","status":400,"code":"invalid_request","errors":{"registrantMobile":["x"],"vehicles":["x"]}}""");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#register");

        page.Find("#register").Click();

        page.WaitForElement("#vehicles-error");
        Assert.Equal(UiText.VehiclesRequiredToRegister, page.Find("#vehicles-error").TextContent);
        Assert.Equal(UiText.FieldRequiredToRegister, page.Find("#registrant-mobile-error").TextContent);
    }

    [Fact]
    public void VehicleInputsStopAtTwoAndReturnAfterRemovingOne()
    {
        IRenderedComponent<Routes> page = Open("/cases/new");
        page.WaitForElement("#add-vehicle").Click();

        Assert.Equal(2, page.FindAll(".vehicle-row").Count);
        Assert.Contains("۲ خودرو", page.Find("#vehicles-hint").TextContent);
        Assert.EndsWith("خودروی دوم", page.Find("label[for=vehicle-1]").TextContent);
        Assert.Empty(page.FindAll("#add-vehicle"));
        page.Find(".vehicle-row button").Click();

        Assert.Single(page.FindAll(".vehicle-row"));
        Assert.NotNull(page.Find("#add-vehicle"));
    }
    private static readonly string AttachmentsPath = $"{CasePath}/attachments";

    private const string OneFile = """{"items":[{"attachmentId":"aaaaaaaa-0000-0000-0000-000000000001","fileName":"report.pdf","mediaType":"application/pdf","sizeBytes":2048,"state":"Available","createdAt":"2026-12-01T08:00:00+00:00"},{"attachmentId":"aaaaaaaa-0000-0000-0000-000000000002","fileName":"photo.png","mediaType":"image/png","sizeBytes":4096,"state":"Quarantined","createdAt":"2026-12-01T08:05:00+00:00"}]}""";

    [Fact]
    public void TheFiles_AreListed_AndOnlyAnAvailableOneCanBeDownloaded()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(AttachmentsPath, HttpStatusCode.OK, OneFile);

        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForElement("#case-group-documents").Click();
        page.WaitForElement(".documents table");
        Assert.Equal(2, page.FindAll(".documents tbody tr").Count);
        Assert.Equal(
            $"api/cases/{CaseId}/attachments/aaaaaaaa-0000-0000-0000-000000000001/content",
            Assert.Single(page.FindAll(".documents tbody a")).GetAttribute("href"));
        Assert.Contains(UiText.DocsStateQuarantined, page.Find(".documents tbody tr:nth-child(2)").TextContent);
        Assert.DoesNotMatch("[0-9]", page.Find(".documents tbody tr").TextContent.Replace("report.pdf", string.Empty));
    }

    [Fact]
    public void TheFiles_ArePaged_LikeTheListOfCases()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(AttachmentsPath, HttpStatusCode.OK, OneFile.Replace("]}", "],\"nextOffset\":15,\"total\":117}"));
        Server.Answer(AttachmentsPath, HttpStatusCode.OK, OneFile.Replace("report.pdf", "older.pdf").Replace("]}", "],\"nextOffset\":30,\"total\":117}"));
        Server.Answer(AttachmentsPath, HttpStatusCode.OK, OneFile.Replace("]}", "],\"nextOffset\":15,\"total\":117}"));
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#case-group-documents").Click();

        page.WaitForElement("#docs-next");
        Assert.Contains("صفحهٔ ۱ از ۸", page.Find(".documents .pager-position").TextContent);
        page.Find("#docs-next").Click();
        page.WaitForAssertion(() => Assert.Contains("older.pdf", page.Find(".documents tbody").TextContent));
        Assert.Contains("صفحهٔ ۲ از ۸", page.Find(".documents .pager-position").TextContent);
        page.Find("#docs-previous").Click();

        page.WaitForAssertion(() => Assert.Equal(["?offset=0&limit=15", "?offset=15&limit=15", "?offset=0&limit=15"],
            Server.Requests.Where(x => x.Path == AttachmentsPath).Select(x => x.Query)));
    }

    /// <summary>The same vehicle keeps its id when the one before it is removed; a new one has none.</summary>
    [Fact]
    public void RemovingTheFirstVehicle_SendsTheOtherWithItsOwnId()
    {
        const string second = "bbbbbbbb-0000-0000-0000-000000000002";
        string two = Case().Replace("\"manualAddress\"", $$"""
            "vehicles":[{"vehicleId":"bbbbbbbb-0000-0000-0000-000000000001","vehicleModel":"Model A"},{"vehicleId":"{{second}}","vehicleModel":"Model B"}],"manualAddress"
            """);
        Server.Answer(CasePath, HttpStatusCode.OK, two, eTag: "\"v1\"");
        Server.Answer(FactsPath, HttpStatusCode.OK, two, eTag: "\"v2\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#vehicle-1");

        page.FindAll(".vehicle-row button")[0].Click();
        page.Find("#add-vehicle").Click();
        page.Find("#vehicle-1").Input("Model C");
        page.Find("#case-form").Submit();

        page.WaitForAssertion(() => Assert.Contains(Server.Requests, x => x.Method == HttpMethod.Put));
        Assert.Contains($$"""
            "vehicles":[{"vehicleModel":"Model B","vehicleId":"{{second}}"},{"vehicleModel":"Model C"}]
            """, Server.Requests.Single(x => x.Method == HttpMethod.Put).Body);
    }

    [Fact]
    public void ACaseWithoutFiles_SaysSo()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(AttachmentsPath, HttpStatusCode.OK, """{"items":[]}""");

        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForElement("#case-group-documents").Click();
        page.WaitForAssertion(() => Assert.Equal(UiText.DocsEmpty, page.Find("#docs-empty").TextContent));
    }

    [Fact]
    public void AnUploadWithoutAConfiguredStore_ShowsThePlainReason_AndStoresNothing()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(AttachmentsPath, HttpStatusCode.OK, """{"items":[]}""");
        Server.Answer(AttachmentsPath, HttpStatusCode.ServiceUnavailable, ScriptedServer.Problem(503, "file_storage_unavailable"));
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#case-group-documents").Click();
        page.WaitForElement("#file-input");

        page.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("%PDF-1.7 synthetic", "report.pdf", contentType: "application/pdf"));
        page.Find("#upload-form").Submit();

        page.WaitForAssertion(() => Assert.Contains(UiText.ForProblem("file_storage_unavailable"), page.Find(".documents [role=alert]").TextContent));
        Sent post = Assert.Single(Server.Posts, x => x.Path == AttachmentsPath);
        Assert.Equal("synthetic-csrf", post.CsrfToken);
    }

    [Fact]
    public void UnavailableMapKeepsTheManualDraftIntact()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(CasePath + "/location/map", HttpStatusCode.ServiceUnavailable, """{"code":"address_lookup_not_configured"}""");
        var page = Open($"/cases/{CaseId}");
        page.WaitForElement("#manual-address").Input("نشانی ساختگی");
        page.FindAll("button").Single(b => b.TextContent.Contains("روی نقشهٔ نشان")).Click();
        page.WaitForAssertion(() => Assert.Contains("نقشه در دسترس نیست", page.Markup));
        Server.Answer(FactsPath, HttpStatusCode.OK, Case(), eTag: "\"v2\"");
        page.Find("#case-form").Submit();
        var put = Assert.Single(Server.Requests, x => x.Method == HttpMethod.Put);
        using var body = JsonDocument.Parse(put.Body);
        Assert.Equal("نشانی ساختگی", body.RootElement.GetProperty("manualAddress").GetString());
        Assert.False(body.RootElement.TryGetProperty("point", out _));
        Assert.Empty(page.FindAll("iframe"));
    }

    [Fact]
    public void ASuccessfulUpload_ReplacesTheFileInput()
    {
        using JsonDocument attachments = JsonDocument.Parse(OneFile);
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(AttachmentsPath, HttpStatusCode.OK, """{"items":[]}""");
        Server.Answer(AttachmentsPath, HttpStatusCode.Created, attachments.RootElement.GetProperty("items")[0].GetRawText());
        Server.Answer(AttachmentsPath, HttpStatusCode.OK, OneFile);
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#case-group-documents").Click();
        page.WaitForElement("#file-input");
        IRenderedComponent<InputFile> input = page.FindComponent<InputFile>();
        InputFile original = input.Instance;

        input.UploadFiles(InputFileContent.CreateFromText("%PDF-1.7 synthetic", "report.pdf", contentType: "application/pdf"));
        page.Find("#upload-form").Submit();

        page.WaitForAssertion(() =>
        {
            Assert.Equal(UiText.DocsUploaded, page.Find(".documents p[role=status]").TextContent);
            Assert.NotSame(original, page.FindComponent<InputFile>().Instance);
        });
    }

    [Fact]
    public void ARegisteredCase_StillOffersTheUpload_AndAClosedOneDoesNot()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(state: "Open"), eTag: "\"v1\"");
        Server.Answer(AttachmentsPath, HttpStatusCode.OK, """{"items":[]}""");
        IRenderedComponent<Routes> open = Open($"/cases/{CaseId}");
        open.WaitForElement("#case-group-documents").Click();
        open.WaitForElement("#upload-form");
    }
    // A moment copied from another program, with or without seconds, is taken apart into its two fields.
    [Theory]
    [InlineData("2026-12-10T07:05:00")]
    [InlineData("2026-12-10T07:05")]
    public void APastAccidentTime_IsSentInTheLocalOffset_WithoutAnError(string reported)
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(FactsPath, HttpStatusCode.OK, Case(), eTag: "\"v2\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#occurred-at");

        page.Find("#occurred-at").Input(reported);
        page.Find("#case-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(UiText.CaseSaved, page.Find("[role=status] p").TextContent));
        Assert.Empty(page.FindAll("#occurred-at-error"));
        Sent put = Assert.Single(Server.Requests, x => x.Method == HttpMethod.Put);
        using JsonDocument body = JsonDocument.Parse(put.Body);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 10, 7, 5, 0, TimeSpan.FromMinutes(210)),
            body.RootElement.GetProperty("accidentOccurredAt").GetDateTimeOffset());
    }

    [Fact]
    public void WrongEntries_AreAllNamedAtOnce_AndNothingIsSentOrLost()
    {
        IRenderedComponent<Routes> page = Open("/cases/new");
        page.WaitForElement("#case-form");
        Assert.Equal("step", page.Find(".case-steps li").GetAttribute("aria-current"));
        Assert.Equal("tel", page.Find("#registrant-mobile").GetAttribute("type"));

        page.Find("#occurred-at").Input("۱۴۰۵/۱۳/۴۵ ۱۰:۰۰");
        page.Find("#registrant-mobile").Input("۰۹۱۲");
        page.Find("#manual-address").Input("نشانی ساختگی");
        page.Find("#case-form").Submit();

        Assert.Equal(UiText.InvalidOccurredAt, page.Find("#occurred-at-error").TextContent);
        Assert.Equal(UiText.InvalidRegistrantMobile, page.Find("#registrant-mobile-error").TextContent);
        Assert.Contains($"{UiText.FieldOccurredAt}، {UiText.FieldRegistrantMobile}", page.Find("#case-form-errors[role=alert]").TextContent);
        Assert.Equal("نشانی ساختگی", page.Find("#manual-address").GetAttribute("value"));
        Assert.Equal("۰۹۱۲", page.Find("#registrant-mobile").GetAttribute("value"));
        Assert.Empty(Server.Posts);
    }

    [Fact]
    public void AfterAStaleAnswer_TheLatestIsShown_AndWhatWasTypedIsListedBesideIt()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(FactsPath, HttpStatusCode.PreconditionFailed, ScriptedServer.Problem(412, "stale_version"));
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v2\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#manual-address");
        string? saved = page.Find("#manual-address").GetAttribute("value");
        page.Find("#manual-address").Input("نشانی تایپ‌شدهٔ من");
        page.Find("#case-form").Submit();

        page.WaitForElement("#reload-latest").Click();

        page.WaitForElement("#unsaved-entries");
        Assert.Equal(["نشانی تایپ‌شدهٔ من"], page.FindAll("#unsaved-entries dd").Select(x => x.TextContent));
        Assert.Equal(saved, page.Find("#manual-address").GetAttribute("value"));
        page.Find("#unsaved-entries button").Click();
        Assert.Empty(page.FindAll("#unsaved-entries"));
    }

    [Fact]
    public void AFutureAccidentTime_IsNamedAsFuture_WhenRegistrationRefusesIt()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        // Saving a draft accepts the time and answers with it; only registering refuses it.
        Server.Answer(
            FactsPath, HttpStatusCode.OK, Case().Replace("2026-11-30T09:30:00+00:00", "2999-01-01T03:35:00+00:00"),
            eTag: "\"v2\"");
        Server.Answer(
            RegisterPath,
            HttpStatusCode.BadRequest,
            """{"type":"urn:insuranceclaims:problem:invalid_request","title":"t","status":400,"code":"invalid_request","errors":{"accidentOccurredAt":["Must not be in the future."]}}""");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#register");

        page.Find("#occurred-at").Input("2999-01-01T07:05:00");
        page.Find("#register").Click();

        page.WaitForElement("#occurred-at-error");
        Assert.Equal(UiText.FieldOccurredAtFuture, page.Find("#occurred-at-error").TextContent);
        Assert.Equal("true", page.Find("#occurred-at").GetAttribute("aria-invalid"));
        Assert.Single(Server.Requests, x => x.Method == HttpMethod.Put);
    }

    [Fact]
    public void TheListOfWhatIsNeeded_FollowsTheForm_AndTheMainButtonFollowsTheList()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(kind: "SingleVehicle"), eTag: "\"v1\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#register");

        Assert.Equal("true", ReadyState(page, "accidentKind"));
        Assert.Equal("true", ReadyState(page, "accidentOccurredAt"));
        Assert.Equal("false", ReadyState(page, "vehicles"));
        Assert.Equal("false", ReadyState(page, "registrantMobile"));
        Assert.Contains("button-secondary", page.Find("#register").ClassName);

        page.Find("#vehicle-0").Input("Model A");
        page.Find("#registrant-mobile").Input("۰۹۱۲۰۰۰۰۰۰۰");

        Assert.All(page.FindAll(".ready-item"), x => Assert.Equal("true", x.GetAttribute("data-done")));
        Assert.DoesNotContain("button-secondary", page.Find("#register").ClassName);
        Assert.NotNull(page.Find("#unsaved-state"));

        page.Find("#occurred-at").Input("۱۴۹۹/۰۱/۰۱");
        Assert.Equal("false", ReadyState(page, "accidentOccurredAt"));
        Assert.Contains("هنوز نرسیده است", page.Find("#occurred-at-hint").TextContent);
        Assert.False(page.Find("#register").HasAttribute("disabled"));
    }

    [Fact]
    public void ATwoVehicleAccident_AsksForBothModels_AndAnotherKindTakesTheEmptyPlaceAway()
    {
        IRenderedComponent<Routes> page = Open("/cases/new");
        Choose(page, "accident-kind", "TwoVehicle");

        Assert.Equal(2, page.FindAll(".vehicle-row").Count);
        Assert.Empty(page.FindAll(".vehicle-row button, #add-vehicle"));
        page.Find("#vehicle-0").Input("Model A");
        Assert.Equal("false", ReadyState(page, "vehicles"));

        Choose(page, "accident-kind", "Pedestrian");
        Assert.Single(page.FindAll(".vehicle-row"));
        Assert.Equal("Model A", page.Find("#vehicle-0").GetAttribute("value"));
        Assert.Equal("true", ReadyState(page, "vehicles"));

        Choose(page, "accident-kind", "TwoVehicle");
        page.Find("#vehicle-1").Input("Model B");
        Choose(page, "accident-kind", "Pedestrian");
        Assert.Equal("Model B", page.Find("#vehicle-1").GetAttribute("value"));
    }

    [Fact]
    public void AnEmptyFirstVehicleBeforeAWrittenSecond_IsNamed_AndNothingMovesOrIsSent()
    {
        IRenderedComponent<Routes> page = Open("/cases/new");
        Choose(page, "accident-kind", "TwoVehicle");
        page.Find("#vehicle-1").Input("Model B");
        page.Find("#case-form").Submit();

        Assert.Equal(UiText.InvalidVehicles, page.Find("#vehicles-error").TextContent);
        Assert.Equal("Model B", page.Find("#vehicle-1").GetAttribute("value"));
        Assert.Empty(Server.Posts);
    }

    [Fact]
    public void AnEmptyVehiclePlace_IsNotSent_AndIsNotAChange()
    {
        Server.Answer("/api/cases", HttpStatusCode.Created, Case(), eTag: "\"v1\"");
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        IRenderedComponent<Routes> page = Open("/cases/new");
        page.WaitForElement("#vehicle-0");
        Assert.Empty(page.FindAll("#unsaved-state"));

        page.Find("#case-form").Submit();

        page.WaitForAssertion(() => Assert.Contains("\"vehicles\":[]", Assert.Single(Server.Posts).Body));
    }

    [Fact]
    public void ADateWithoutItsTime_AsksForTheTime_AndADayButtonFillsTheDate()
    {
        IRenderedComponent<Routes> page = Open("/cases/new");
        page.WaitForElement("#occurred-yesterday").Click();
        Assert.Contains("(دیروز)", page.Find("#occurred-at-hint").TextContent);

        page.Find("#case-form").Submit();

        Assert.Contains("ساعت", page.Find("#occurred-at-error").TextContent);
        Assert.Equal("true", page.Find("#occurred-time").GetAttribute("aria-invalid"));
        Assert.False(page.Find("#occurred-at").HasAttribute("aria-invalid"));
        Assert.Empty(Server.Posts);
    }

    [Fact]
    public void AMomentPastedIntoTheDate_FillsBothFields_AndIsSaidBackInWords()
    {
        IRenderedComponent<Routes> page = Open("/cases/new");
        page.WaitForElement("#occurred-at").Input("۱۴۰۵/۰۱/۲۱ ۱۴:۳۰");

        Assert.Equal("۱۴۰۵/۰۱/۲۱", page.Find("#occurred-at").GetAttribute("value"));
        Assert.Equal("۱۴:۳۰", page.Find("#occurred-time").GetAttribute("value"));
        Assert.Contains("جمعه ۲۱ فروردین ۱۴۰۵، ساعت ۱۴:۳۰", page.Find("#occurred-at-hint").TextContent);
    }

    [Fact]
    public void AnAnswerCanBeTakenBack_AndTheDraftIsSentWithoutIt()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(), eTag: "\"v1\"");
        Server.Answer(FactsPath, HttpStatusCode.OK, Case(), eTag: "\"v2\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForElement("#loss-kind .choice-clear").Click();
        Assert.Empty(page.FindAll("#loss-kind input[checked]"));
        page.Find("#case-form").Submit();

        page.WaitForAssertion(() => Assert.Contains(
            "\"lossKind\":null", Assert.Single(Server.Requests, x => x.Method == HttpMethod.Put).Body));
    }

    [Fact]
    public void WhenTheChoicesCannotBeRead_TheyAreAskedForAgain_AndWhatWasTypedStays()
    {
        const string options = "/api/cases/registration-options";
        Server.Answer(options, HttpStatusCode.ServiceUnavailable, ScriptedServer.Problem(503, "dependency_unavailable"));
        Server.Answer(options, HttpStatusCode.OK, """{"accidentKinds":["Pedestrian"],"lossKinds":["Bodily"]}""");
        IRenderedComponent<Routes> page = Open("/cases/new");
        page.WaitForElement("#manual-address").Input("نشانی ساختگی");

        page.Find("#retry-options").Click();

        page.WaitForElement("#accident-kind input[value='Pedestrian']");
        Assert.Equal("نشانی ساختگی", page.Find("#manual-address").GetAttribute("value"));
    }

    [Fact]
    public void ARegisteredCase_ShowsEachVehicle_TheMobileAndThePoint_ToBeRead()
    {
        string open = Case("Closed").Replace("\"manualAddress\"", "\"vehicles\":[{\"vehicleModel\":\"Model A\"},{\"vehicleModel\":\"Model B\"}],\"registrantMobile\":\"09120000000\",\"point\":{\"latitude\":35.702000,\"longitude\":51.402},\"manualAddress\"");
        Server.Answer(CasePath, HttpStatusCode.OK, open, eTag: "\"v1\"");

        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForElement("#case-facts");
        Assert.Equal(["خودروی اول", "خودروی دوم"], page.FindAll("#case-facts dt").Take(2).Select(x => x.TextContent));
        Assert.Equal(["Model A", "Model B", "۰۹۱۲۰۰۰۰۰۰۰", "Synthetic street 1", "35.702, 51.402"],
            page.FindAll("#case-facts dd").Select(x => x.TextContent.Trim()));
    }
}
