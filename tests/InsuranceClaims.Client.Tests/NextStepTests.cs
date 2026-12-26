using System.Net;
using Bunit;
using InsuranceClaims.Client.Assessments;
using InsuranceClaims.Client.Cases;
using InsuranceClaims.Client.Claims;
using InsuranceClaims.Client.Resources;
using InsuranceClaims.Client.Review;
using Xunit;

namespace InsuranceClaims.Client.Tests;

/// <summary>The next step of a case: whose turn it is, where the one button leads, and what the page asks to know it.</summary>
public sealed class NextStepTests : ClientTestContext
{
    private static readonly Guid CaseId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly string CasePath = $"/api/cases/{CaseId}";
    private static readonly string StatusPath = $"{CasePath}/assessment/status";
    private static readonly string ClaimsPath = $"{CasePath}/claims";

    // ---------- The rules ----------

    [Theory]
    [InlineData("NotOffered", "You", true, "نوبت شما", "فرستادن برای ارزیاب‌ها", "assessment")]
    [InlineData("NotOffered", "Broker", false, "نوبت کارگزار", "دیدن وضعیت ارزیابی", "assessment")]
    [InlineData("OfferEnded", "You", true, "نوبت شما", "رفتن به ارزیابی", "assessment")]
    [InlineData("Offered", "Assessor", false, "نوبت ارزیاب", "دیدن وضعیت ارزیابی", "assessment")]
    [InlineData("Accepted", "Assessor", false, "نوبت ارزیاب", "دیدن وضعیت ارزیابی", "assessment")]
    [InlineData("InProgress", "Assessor", false, "نوبت ارزیاب", "دیدن وضعیت ارزیابی", "assessment")]
    [InlineData("AwaitingDocuments", "Assessor", false, "نوبت ارزیاب", "دیدن مدارک درخواست‌شده", "requests")]
    [InlineData("ReportSubmitted", "You", true, "نوبت شما", "بررسی گزارش ارزیاب", "assessment")]
    [InlineData("ReportSubmitted", "Broker", false, "نوبت کارگزار", "دیدن وضعیت ارزیابی", "assessment")]
    [InlineData("BodilyOnly", "None", false, null, "رفتن به ارزیابی", "assessment")]
    public void TheAssessment_SaysWhoseTurnItIs(string status, string turn, bool mine, string? words, string action, string section)
    {
        CaseStep step = CaseSteps.Confirmed(new(status, turn), null)!;

        Assert.Equal((CaseSteps.Assessment, words, mine, action, section), (step.Stage, step.Turn, step.Mine, step.Action, step.Section));
    }

    [Theory]
    [InlineData("", CaseSteps.Claim, true, "ساختن درخواست خسارت", "claims")]
    [InlineData("Draft", CaseSteps.Claim, true, "تکمیل و ارسال به بیمه", "claims")]
    [InlineData("Revising", CaseSteps.Claim, true, "تکمیل و ارسال به بیمه", "claims")]
    [InlineData("Submitted", CaseSteps.Claim, false, "دیدن درخواست‌ها", "claims")]
    [InlineData("UnderReview", CaseSteps.Claim, false, "دیدن درخواست‌ها", "claims")]
    [InlineData("RequiresCorrection", CaseSteps.Claim, true, "اصلاح درخواست", "claims")]
    [InlineData("CorrectableRejection", CaseSteps.Claim, true, "اصلاح درخواست", "claims")]
    [InlineData("AwaitingReassessment", CaseSteps.Claim, true, "درخواست ارزیابی دوباره", "assessment")]
    [InlineData("Accepted", CaseSteps.Closing, true, "رفتن به پرداخت و بستن", "finance")]
    [InlineData("FinalRejection,Cancelled", CaseSteps.Closing, true, "رفتن به پرداخت و بستن", "finance")]
    // What waits for the brokerage comes before what waits for the insurer.
    [InlineData("Submitted,Accepted,RequiresCorrection", CaseSteps.Claim, true, "اصلاح درخواست", "claims")]
    [InlineData("Submitted,Draft", CaseSteps.Claim, true, "تکمیل و ارسال به بیمه", "claims")]
    [InlineData("Accepted,UnderReview", CaseSteps.Claim, false, "دیدن درخواست‌ها", "claims")]
    public void AfterTheReport_TheClaimsDecide(string states, int stage, bool mine, string action, string section)
    {
        CaseStep step = CaseSteps.Confirmed(new("ReportApproved", "None"), Claims(states, all: true))!;

        Assert.Equal((stage, mine, action, section), (step.Stage, step.Mine, step.Action, step.Section));
    }

    /// <summary>A claim that has gone to the insurer is past the assessment, even if none is on record. A draft is not.</summary>
    [Theory]
    [InlineData("", "assessment")]
    [InlineData("Draft,Cancelled", "assessment")]
    [InlineData("Submitted", "claims")]
    [InlineData("Accepted", "finance")]
    public void WithoutAnAssessment_ASentClaimDecides(string states, string section)
    {
        Assert.Equal(section, CaseSteps.Confirmed(new("NotOffered", "You"), Claims(states, all: true))!.Section);
        Assert.True(CaseSteps.NeedsClaims(new("NotOffered", "You"), "Financial"));
        Assert.False(CaseSteps.NeedsClaims(new("NotOffered", "You"), "Both"));
        Assert.False(CaseSteps.NeedsClaims(new("InProgress", "Assessor"), "Financial"));
    }

    /// <summary>The main button is only for who may act. Anyone else is told whose turn it is.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("Draft")]
    [InlineData("RequiresCorrection")]
    [InlineData("AwaitingReassessment")]
    [InlineData("Accepted")]
    public void WithoutThePermission_ItIsNeverMyTurn(string states)
    {
        CaseStep limited = CaseSteps.Confirmed(new("ReportApproved", "None"), Claims(states, all: false))!;
        CaseStep unreadable = CaseSteps.Confirmed(new("ReportApproved", "None"), null)!;

        Assert.Equal((false, "نوبت کارگزار دارای دسترسی", "دیدن این بخش"), (limited.Mine, limited.Turn, limited.Action));
        Assert.Equal((false, "نوبت کارگزار", null, null), (unreadable.Mine, unreadable.Turn, unreadable.Action, unreadable.Section));
        Assert.False(CaseSteps.FirstReview(null).Mine);
        Assert.False(CaseSteps.FirstReview(new CaseReviewPermissions(true, false, true, true)).Mine);
        Assert.True(CaseSteps.FirstReview(new CaseReviewPermissions(true, true, false, true)).Mine);
    }

    [Theory]
    [InlineData("Submitted", true, false, false, false, true, "رفتن به آغاز بررسی")]
    [InlineData("Submitted", false, false, false, false, false, null)]
    [InlineData("UnderReview", false, true, false, false, true, "رفتن به ثبت نتیجه")]
    [InlineData("UnderReview", false, false, false, false, false, null)]
    [InlineData("Accepted", false, false, true, true, true, "رفتن به ثبت مبلغ")]
    [InlineData("Accepted", false, false, true, false, false, null)]
    [InlineData("Accepted", false, false, false, true, false, null)]
    [InlineData("RequiresCorrection", false, false, false, false, false, null)]
    public void TheInsurer_IsToldOnlyWhatItMayDo(string state, bool start, bool respond, bool amount, bool evidence, bool mine, string? action)
    {
        CaseStep step = CaseSteps.ForInsurer(new ReferralDetail(Guid.NewGuid(), 1, DateTimeOffset.UnixEpoch, state, [],
            new ReferralPermissions(start, respond, amount, evidence), null, null))!;

        Assert.Equal((mine, action), (step.Mine, step.Action));
    }

    private static ClaimList Claims(string states, bool all) => new(
        [.. states.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => new ClaimSummary(Guid.NewGuid(), x, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 1))],
        new ClaimPermissions(all, all, all, all, all));

    // ---------- The page ----------

    [Fact]
    public void ADraft_NamesWhatIsMissing_LeadsToIt_AndAsksNothingMore()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case("Draft", null), eTag: "\"v1\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForElement("#next-step-go");
        Assert.Equal("نوبت شما", page.Find(".next-step-turn").TextContent);
        Assert.Contains(UiText.FieldRegistrantMobile, page.Find("#next-step").TextContent);
        Assert.Equal(UiText.RouteRegister, page.Find(".case-path [aria-current=step] .step-name").TextContent);
        page.Find("#next-step-go").Click();
        Assert.NotEmpty(JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);

        // The box follows the form while it is filled, without a request.
        page.Find("#registrant-mobile").Input("09120000000");
        page.Find("#vehicle-0").Input("Model A");
        Assert.Equal("رفتن به ثبت نهایی", page.Find("#next-step-go").TextContent);
        Assert.DoesNotContain(Server.Requests, x => x.Path == StatusPath || x.Path == ClaimsPath || x.Path == $"{CasePath}/review");
    }

    [Theory]
    [InlineData(true, "نوبت شما", "button")]
    [InlineData(false, "نوبت اپراتور", "button button-secondary")]
    public void ARegisteredCase_WaitsForTheReview_OfWhoMayConfirmIt(bool confirms, string turn, string look)
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case("Open", "NotConfirmed"), eTag: "\"v1\"");
        Server.Answer($"{CasePath}/review", HttpStatusCode.OK, Review(confirms));
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForElement("#next-step-go");
        Assert.Equal(turn, page.Find(".next-step-turn").TextContent);
        Assert.Equal(look, page.Find("#next-step-go").GetAttribute("class"));
        Assert.Single(Server.Requests, x => x.Path == $"{CasePath}/review");
        Assert.DoesNotContain(Server.Requests, x => x.Path == StatusPath);
    }

    /// <summary>The full assessment is a recorded access to the report. Opening a case must not cause one.</summary>
    [Fact]
    public void AConfirmedCase_AsksOnlyForTheStatus_AndTheButtonOpensTheSection()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case("Open", "Ready"), eTag: "\"v1\"");
        Server.Answer(StatusPath, HttpStatusCode.OK, """{"status":"ReportSubmitted","turn":"You"}""");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForElement("#next-step-go");
        Assert.Equal("گزارش ارزیاب را بررسی کنید", page.Find("#next-step-title").TextContent);
        Assert.Equal(UiText.RouteAssess, page.Find(".case-path [aria-current=step] .step-name").TextContent);
        Assert.DoesNotContain(Server.Requests, x => x.Path == $"{CasePath}/assessment" || x.Path == ClaimsPath);

        Server.Answer(CasePath, HttpStatusCode.OK, Case("Open", "Ready"), eTag: "\"v1\"");
        Server.Answer($"{CasePath}/assessment", HttpStatusCode.OK, """{"offers":[],"assignments":[]}""");
        page.Find("#next-step-go").Click();

        page.WaitForElement("#case-section #case-assessment-title");
        Assert.Empty(Server.Posts);
    }

    [Fact]
    public void WhenClaimsMayNotBeRead_TheTurnIsTheBrokers_AndNothingLooksBroken()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case("Open", "Ready"), eTag: "\"v1\"");
        Server.Answer(StatusPath, HttpStatusCode.OK, """{"status":"ReportApproved","turn":"None"}""");
        Server.Answer(ClaimsPath, HttpStatusCode.Forbidden, ScriptedServer.Problem(403, "permission_denied"));
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForAssertion(() => Assert.Equal("نوبت کارگزار", page.Find(".next-step-turn").TextContent));
        Assert.Empty(page.FindAll("#next-step-go, #next-step-retry, [role=alert]"));
    }

    [Fact]
    public void AFailedStatus_IsSaid_NeverGuessed_AndCanBeAskedForAgain()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case("Open", "Ready"), eTag: "\"v1\"");
        Server.Answer(StatusPath, HttpStatusCode.ServiceUnavailable, ScriptedServer.Problem(503, "dependency_unavailable"));
        Server.Answer(StatusPath, HttpStatusCode.OK, """{"status":"Offered","turn":"Assessor"}""");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForElement("#next-step-retry");
        Assert.Empty(page.FindAll(".next-step-turn, .case-path [aria-current=step]"));
        Assert.Equal(2, page.FindAll(".case-path .step-done").Count);
        page.Find("#next-step-retry").Click();

        page.WaitForAssertion(() => Assert.Equal("نوبت ارزیاب", page.Find(".next-step-turn").TextContent));
    }

    /// <summary>What a section changes shows in the box at once: the confirmed review makes room for the assessment.</summary>
    [Fact]
    public void ConfirmingTheReview_MovesTheBoxOn()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case("Open", "NotConfirmed"), eTag: "\"v1\"");
        Server.Answer($"{CasePath}/review", HttpStatusCode.OK, Review(true), eTag: "\"v1\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#next-step-go");

        AnswerReviewSection("NotConfirmed");
        page.Find("#next-step-go").Click();
        page.WaitForElement("#confirm-review-form");
        Server.Answer($"{CasePath}/review/confirm", HttpStatusCode.OK, Review(true, "Ready"), eTag: "\"v2\"");
        AnswerReviewSection("Ready");
        Server.Answer(CasePath, HttpStatusCode.OK, Case("Open", "Ready"), eTag: "\"v2\"");
        Server.Answer(StatusPath, HttpStatusCode.OK, """{"status":"NotOffered","turn":"You"}""");
        Server.Answer(ClaimsPath, HttpStatusCode.Forbidden, ScriptedServer.Problem(403, "permission_denied"));
        page.Find("#confirm-review-form").Submit();

        page.WaitForAssertion(() => Assert.Equal("فرستادن برای ارزیاب‌ها", page.Find("#next-step-go").TextContent));
        Assert.Contains(page.FindAll("[role=status]"), x => x.TextContent.Contains("تأیید شد"));
    }

    [Theory]
    [InlineData("Closed", "پرونده بسته شده است")]
    [InlineData("Cancelled", "پرونده لغو شده است")]
    [InlineData("Duplicate", "این پرونده تکراری است")]
    public void AnEndedCase_SaysSo_WithoutAButtonOrARequest(string state, string title)
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case(state, "Ready"), eTag: "\"v1\"");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");

        page.WaitForAssertion(() => Assert.Equal(title, page.Find("#next-step-title").TextContent));
        Assert.Empty(page.FindAll("#next-step-go, .next-step-turn"));
        Assert.DoesNotContain(Server.Requests, x => x.Path == StatusPath);
    }

    [Fact]
    public void TheInsurersPage_LeadsToTheAnswer_AndSaysWhenTheTurnIsOver()
    {
        const string id = "33333333-2222-4333-8444-555555555555";
        string path = $"/api/insurer/claim-referrals/{id}";
        string Referral(string state, bool respond) => $$$"""
            {"referralId":"{{{id}}}","claimVersionNumber":1,"submittedAt":"2026-12-20T08:00:00Z","state":"{{{state}}}","history":[],
             "permissions":{"startReview":false,"respond":{{{(respond ? "true" : "false")}}},"approveInitialAmount":false,"amountEvidenceConfigured":false}}
            """;
        Server.Answer(path, HttpStatusCode.OK, Referral("UnderReview", true), eTag: "\"v1\"");
        IRenderedComponent<Routes> page = Open($"/insurer/claim-referrals/{id}");

        page.WaitForElement("#next-step-go").Click();
        Assert.NotEmpty(JSInterop.Invocations["Blazor._internal.domWrapper.focus"]);
        Server.Answer(path + "/response", HttpStatusCode.OK, Referral("RequiresCorrection", false), eTag: "\"v2\"");
        Server.Answer(path, HttpStatusCode.OK, Referral("RequiresCorrection", false), eTag: "\"v2\"");
        page.Find("#referral-outcome").Change("RequiresCorrection");
        page.Find("#referral-reason").Input("Synthetic");
        page.Find("#referral-response").Submit();

        page.WaitForAssertion(() => Assert.Equal("نوبت کارگزار", page.Find(".next-step-turn").TextContent));
        Assert.Empty(page.FindAll("#next-step-go"));
    }

    // ---------- The five tabs ----------

    /// <summary>Every section that was a tab is still reached by its own key: by a link, and by its button inside a tab.</summary>
    [Theory]
    [InlineData("accident", "case-group-accident")]
    [InlineData("parties", "case-group-accident")]
    [InlineData("policies", "case-group-accident")]
    [InlineData("documents", "case-group-documents")]
    [InlineData("review", "case-group-review")]
    [InlineData("assessment", "case-group-review")]
    [InlineData("claims", "case-group-claims")]
    [InlineData("finance", "case-group-claims")]
    [InlineData("history", "case-tab-history")]
    [InlineData("requests", "case-group-documents")]
    [InlineData("something-else", "case-group-accident")]
    public void ALinkToASection_OpensItInsideItsTab(string key, string tab)
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case("Closed", "Ready"), eTag: "\"v1\"");
        foreach (string path in new[] { "", "/parties", "/insurance-policies", "/review", "/duplicate-candidates", "/document-requests",
            "/attachments", "/assessment", "/claims", "/closure-readiness", "/history" })
        {
            Server.Answer(CasePath + path, HttpStatusCode.Forbidden, ScriptedServer.Problem(403, "permission_denied"));
        }

        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}?tab={key}");

        page.WaitForElement(".route-tabs");
        Assert.Equal(5, page.FindAll(".route-tabs > button").Count);
        Assert.Equal(tab, Assert.Single(page.FindAll(".route-tabs > [aria-pressed=true]")).Id);
        Assert.Equal(key == "something-else" ? "case-tab-accident" : $"case-tab-{key}",
            page.FindAll(".section-tabs > [aria-pressed=true]").Concat(page.FindAll(".route-tabs > #case-tab-history[aria-pressed=true]")).Single().Id);
    }

    [Fact]
    public void TheTabWithTheNextStep_IsMarkedInWords_AndOpensOnIt()
    {
        Server.Answer(CasePath, HttpStatusCode.OK, Case("Open", "Ready"), eTag: "\"v1\"");
        Server.Answer(StatusPath, HttpStatusCode.OK, """{"status":"AwaitingDocuments","turn":"Assessor"}""");
        IRenderedComponent<Routes> page = Open($"/cases/{CaseId}");
        page.WaitForElement("#next-step-go");

        Assert.Contains("قدم بعدی اینجاست", page.Find("#case-group-documents").TextContent);
        Assert.Single(page.FindAll(".next-mark"));
        AnswerReviewSection("Ready");
        page.Find("#case-group-documents").Click();

        // The requests moved here from the first review, and only what this section shows is asked for.
        page.WaitForElement("#review-new-doc-request");
        Assert.Equal("true", page.Find("#case-tab-requests").GetAttribute("aria-pressed"));
        Assert.Empty(page.FindAll("#confirm-review-form, #review-duplicates"));
        Assert.DoesNotContain(Server.Requests, x => x.Path == $"{CasePath}/duplicate-candidates");
    }

    private void AnswerReviewSection(string readiness)
    {
        string tag = readiness == "Ready" ? "\"v2\"" : "\"v1\"";
        Server.Answer(CasePath, HttpStatusCode.OK, Case("Open", readiness), eTag: tag);
        Server.Answer($"{CasePath}/parties", HttpStatusCode.OK, """{"parties":[]}""", eTag: tag);
        Server.Answer($"{CasePath}/review", HttpStatusCode.OK, Review(true, readiness), eTag: tag);
        Server.Answer($"{CasePath}/duplicate-candidates", HttpStatusCode.OK, """{"items":[]}""");
        Server.Answer($"{CasePath}/document-requests", HttpStatusCode.OK, """{"items":[]}""");
    }

    private static string Review(bool confirms, string readiness = "NotConfirmed") =>
        $$$"""{"caseId":"{{{CaseId}}}","reviewReadiness":"{{{readiness}}}","permissions":{"updateDetails":true,"confirmReview":{{{(confirms ? "true" : "false")}}},"resolveDuplicate":false,"manageDocumentRequests":true,"correctRegistration":false}}""";

    private static string Case(string state, string? readiness) =>
        $$"""{"caseId":"{{CaseId}}","state":"{{state}}","createdAt":"2026-12-01T08:00:00+00:00","accidentKind":"SingleVehicle","lossKind":"Financial","accidentOccurredAt":"2026-11-30T09:30:00+00:00","manualAddress":"Synthetic street 1"{{(readiness is null ? null : $",\"reviewReadiness\":\"{readiness}\"")}}}""";

    private IRenderedComponent<Routes> Open(string address)
    {
        Server.SignedIn = true;
        Navigation.NavigateTo(address);
        return Render<Routes>();
    }
}
