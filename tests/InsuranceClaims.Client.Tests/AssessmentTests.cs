using System.Net;
using Bunit;
using Xunit;

namespace InsuranceClaims.Client.Tests;

/// <summary>The assessor's workspace with a draft that was saved before.</summary>
public sealed class AssessmentTests : ClientTestContext
{
    private const string Assignment = "11111111-2222-4333-8444-555555555555";
    private const string Case = "22222222-2222-4333-8444-555555555555";
    private const string File = "33333333-2222-4333-8444-555555555555";

    /// <summary>Taking a file out is a change that is not saved, so the report can no longer be sent.</summary>
    [Fact]
    public void ASavedDraft_CanBeSent_UntilItsAttachmentsChange()
    {
        IRenderedComponent<Routes> page = Open();

        page.WaitForElement("[data-open-dialog=submit-assessment]");
        Assert.Contains("۹٬۴۲۰٬۰۰۰ تومان", page.Find("#submit-assessment").TextContent);
        page.WaitForAssertion(() => Assert.Contains("rear.jpg", page.Find("#assessment-form label.check bdi").TextContent));

        page.FindAll("#assessment-form label.check").Single(x => x.TextContent.Trim() == "rear.jpg")
            .QuerySelector("input")!.Change(false);

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("[data-open-dialog=submit-assessment]")));
        Assert.Contains("ابتدا پیش‌نویس را ذخیره کنید", page.Find(".form-end").TextContent);
    }

    [Fact]
    public void ADraft_IsNotSent_BeforeTheAssessmentHasStarted()
    {
        IRenderedComponent<Routes> page = Open(progress: "Assigned");

        page.WaitForAssertion(() => Assert.Contains("آغاز ارزیابی", page.Find(".form-end").TextContent));
        Assert.Empty(page.FindAll("[data-open-dialog=submit-assessment]"));
    }

    /// <summary>Someone else, or another tab, saved first: what was typed here stays and is shown beside the saved version.</summary>
    [Fact]
    public void AStaleSave_KeepsTheDraft_ShowsTheNewVersion_AndSavesOverItOnlyWhenChosen()
    {
        IRenderedComponent<Routes> page = Open();
        page.WaitForElement("#report-notes").Input("What I typed");
        page.Find("#report-amount").Input("5000");
        Server.Answer(Report, HttpStatusCode.PreconditionFailed, ScriptedServer.Problem(412, "stale_version"));
        AnswerReport("InProgress", "Saved elsewhere", "v2");

        page.Find("#assessment-form").Submit();

        page.WaitForElement("#draft-conflict");
        Assert.Equal("What I typed", page.Find("#report-notes").GetAttribute("value"));
        Assert.Equal("5000", page.Find("#report-amount").GetAttribute("value"));
        Assert.Contains("What I typed", page.Find("#draft-conflict").TextContent);
        Assert.Contains("Saved elsewhere", page.Find("#draft-conflict").TextContent);
        Assert.True(page.Find("#save-assessment").HasAttribute("disabled"));

        page.Find("#keep-draft").Click();
        Assert.Empty(page.FindAll("#draft-conflict"));
        AnswerReport("InProgress", "What I typed", "v3");
        page.Find("#assessment-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(["\"v1\"", "\"v2\""],
            Server.Requests.Where(x => x.Method == HttpMethod.Put).Select(x => x.IfMatch)));
        Assert.Contains("What I typed", Server.Requests.Last(x => x.Method == HttpMethod.Put).Body);
    }

    [Theory]
    [InlineData(false, "What I typed")]
    [InlineData(true, "Saved elsewhere")]
    public void TheNewVersion_ReplacesTheDraft_OnlyAfterAConfirmation(bool confirmed, string expected)
    {
        IRenderedComponent<Routes> page = Open();
        JSInterop.Setup<bool>("confirm", _ => true).SetResult(confirmed);
        page.WaitForElement("#report-notes").Input("What I typed");
        AnswerReport("InProgress", "Saved elsewhere", "v2");

        page.Find("#reload-assessment").Click();
        page.WaitForElement("#use-latest").Click();

        page.WaitForAssertion(() => Assert.Equal(expected, page.Find("#report-notes").GetAttribute("value")));
        Assert.Equal(confirmed ? 0 : 1, page.FindAll("#draft-conflict").Count);
        Assert.Single(JSInterop.Invocations["confirm"]);
    }

    /// <summary>Reloading must not cost the text when the server cannot be reached for a moment.</summary>
    [Fact]
    public void AReloadThatFails_KeepsTheDraft()
    {
        IRenderedComponent<Routes> page = Open();
        page.WaitForElement("#report-notes").Input("What I typed");
        Server.Answer(Report, HttpStatusCode.ServiceUnavailable, ScriptedServer.Problem(503, "service_unavailable"));

        page.Find("#reload-assessment").Click();

        page.WaitForElement("[role=alert]");
        Assert.Equal("What I typed", page.Find("#report-notes").GetAttribute("value"));
    }

    [Fact]
    public void AReloadWithoutChanges_AsksNothing()
    {
        IRenderedComponent<Routes> page = Open();
        page.WaitForElement("#report-notes");
        AnswerReport("InProgress", "Saved elsewhere", "v2");

        page.Find("#reload-assessment").Click();

        page.WaitForAssertion(() => Assert.Equal("Saved elsewhere", page.Find("#report-notes").GetAttribute("value")));
        Assert.Empty(page.FindAll("#draft-conflict"));
        Assert.Empty(JSInterop.Invocations["confirm"]);
    }

    /// <summary>Nothing was typed, so the new version may simply come; the action was not done and that is said.</summary>
    [Fact]
    public void AStaleActionWithoutChanges_LoadsTheNewVersion()
    {
        IRenderedComponent<Routes> page = Open(progress: "Assigned");
        page.WaitForElement("#report-notes");
        Server.Answer($"/api/assignments/{Assignment}/progress", HttpStatusCode.PreconditionFailed, ScriptedServer.Problem(412, "stale_version"));
        AnswerReport("InProgress", "Saved elsewhere", "v2");

        page.Find(".assessment-progress button").Click();

        page.WaitForAssertion(() => Assert.Equal("Saved elsewhere", page.Find("#report-notes").GetAttribute("value")));
        Assert.Empty(page.FindAll("#draft-conflict"));
        Assert.Contains("اقدام شما ثبت نشد", page.Markup);
    }

    /// <summary>The list shows a page; the choices of the report hold every file, also those of the later pages.</summary>
    [Fact]
    public void AFileOfALaterPage_CanBeChosenForTheReport()
    {
        const string older = "44444444-2222-4333-8444-555555555555";
        string Files(string id, string name, string rest) => $$"""
            {"items":[{"attachmentId":"{{id}}","fileName":"{{name}}","mediaType":"image/jpeg","sizeBytes":2048,
              "state":"Available","createdAt":"2026-12-20T08:30:00Z"}]{{rest}},"total":101}
            """;
        IRenderedComponent<Routes> page = Open(files:
            [Files(File, "rear.jpg", ",\"nextOffset\":15"), Files(File, "rear.jpg", ",\"nextOffset\":100"), Files(older, "older.jpg", "")]);

        page.WaitForAssertion(() => Assert.Equal(["older.jpg", "rear.jpg"],
            page.FindAll("#assessment-form label.check").Select(x => x.TextContent.Trim()).Order()));
        Assert.Equal(["?offset=0&limit=15", "?offset=0&limit=100", "?offset=100&limit=100"],
            Server.Requests.Where(x => x.Path.EndsWith("/attachments", StringComparison.Ordinal)).Select(x => x.Query));
    }

    /// <summary>The access ends with the assignment, and the case goes from the page; the person's own words can still be copied.</summary>
    [Fact]
    public void WhenTheAssignmentHasEnded_TheTypedTextCanStillBeCopied()
    {
        IRenderedComponent<Routes> page = Open();
        page.WaitForElement("#report-notes").Input("What I typed");
        Server.Answer(Report, HttpStatusCode.PreconditionFailed, ScriptedServer.Problem(412, "stale_version"));
        Server.Answer(Report, HttpStatusCode.NotFound, ScriptedServer.Problem(404, "resource_unavailable"));

        page.Find("#assessment-form").Submit();

        page.WaitForElement("#lost-draft");
        Assert.Contains("What I typed", page.Find("#lost-draft").TextContent);
        Assert.Empty(page.FindAll("#assessment-form"));
        Assert.DoesNotContain("Synthetic model", page.Markup);
    }

    [Theory]
    [InlineData("Assigned", "نوبت شما", "رفتن به آغاز ارزیابی")]
    [InlineData("AwaitingDocuments", "منتظر مدارک", "رفتن به ادامهٔ ارزیابی")]
    [InlineData("InProgress", "نوبت شما", "رفتن به ارسال گزارش")]
    public void TheNextStep_FollowsTheProgress_AndOnlyMovesTheFocus(string progress, string turn, string action)
    {
        IRenderedComponent<Routes> page = Open(progress);

        page.WaitForElement("#next-step-go");
        Assert.Equal((turn, action), (page.Find(".next-step-turn").TextContent, page.Find("#next-step-go").TextContent));
        page.Find("#next-step-go").Click();
        Assert.NotEmpty(JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);
        Assert.DoesNotContain(Server.Requests, x => x.Method != HttpMethod.Get);

        // What is typed and not saved cannot be sent yet, so the step is the form again.
        page.Find("#report-notes").Input("What I typed");
        Assert.Equal(progress == "InProgress" ? "رفتن به فرم گزارش" : action, page.Find("#next-step-go").TextContent);
    }

    [Fact]
    public void AfterSending_TheTurnIsTheBrokers()
    {
        IRenderedComponent<Routes> page = Open();
        page.WaitForElement("[data-open-dialog=submit-assessment]");
        Server.Answer($"{Report}/submit", HttpStatusCode.OK, $$"""
            {"assignment":{"assignmentId":"{{Assignment}}","caseId":"{{Case}}","offerId":"{{Case}}","state":"Submitted",
              "acceptedAt":"2026-12-20T08:00:00Z","acceptedByAccountId":"{{Case}}","version":"v2","progressState":"InProgress"},"versions":[]}
            """, eTag: "\"v2\"");

        page.Find("#submit-assessment button.button:not([data-close-dialog])").Click();

        page.WaitForAssertion(() => Assert.Equal("نوبت کارگزار", page.Find(".next-step-turn").TextContent));
        Assert.Empty(page.FindAll("#next-step-go, #assessment-form"));
    }

    private const string Report = $"/api/assignments/{Assignment}/report";

    private void AnswerReport(string progress, string notes, string version) =>
        Server.Answer(Report, HttpStatusCode.OK, $$$"""
            {"assignment":{"assignmentId":"{{{Assignment}}}","caseId":"{{{Case}}}","offerId":"{{{Case}}}","state":"Active",
              "acceptedAt":"2026-12-20T08:00:00Z","acceptedByAccountId":"{{{Case}}}","version":"{{{version}}}","progressState":"{{{progress}}}",
              "case":{"accidentKind":"SingleVehicle","lossKind":"Financial","vehicleModels":["Synthetic model"]}},
             "versions":[{"versionNumber":1,"state":"Draft","estimatedFinancialAmountRials":94200000,"notes":"{{{notes}}}",
              "attachmentIds":["{{{File}}}"],"attachmentVersions":[],"createdAt":"2026-12-20T09:00:00Z","damageItems":[]}]}
            """, eTag: $"\"{version}\"");

    private IRenderedComponent<Routes> Open(string progress = "InProgress", string[]? files = null)
    {
        Server.SignedIn = true;
        AnswerReport(progress, "Synthetic", "v1");
        foreach (string answer in files ?? [$$"""
            {"items":[{"attachmentId":"{{File}}","fileName":"rear.jpg","mediaType":"image/jpeg","sizeBytes":2048,
              "state":"Available","createdAt":"2026-12-20T08:30:00Z"}]}
            """])
        {
            Server.Answer($"/api/assignments/{Assignment}/attachments", HttpStatusCode.OK, answer);
        }

        Navigation.NavigateTo($"/assessments/{Assignment}");
        return Render<Routes>();
    }
}
