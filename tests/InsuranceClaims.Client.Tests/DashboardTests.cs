using System.Net;
using System.Text.Json;
using Bunit;
using InsuranceClaims.Client.Resources;
using Xunit;

namespace InsuranceClaims.Client.Tests;

public sealed class DashboardTests : ClientTestContext
{
    private IRenderedComponent<Routes> Open(string address)
    {
        Server.SignedIn = true;
        Navigation.NavigateTo(address);
        return Render<Routes>();
    }

    [Fact]
    public void TheHome_ShowsTheServersCounts_InPersianDigits()
    {
        Server.Answer(
            "/api/cases/summary",
            HttpStatusCode.OK,
            """{"total":15,"byState":[{"state":"Draft","count":4},{"state":"Open","count":9},{"state":"Closed","count":2}]}""");

        IRenderedComponent<Routes> page = Open("/");

        page.WaitForElement(".home-results .state-chart a");
        // Every state keeps its place, also the ones without a case.
        Assert.Equal(["۴", "۹", "۰", "۰", "۰", "۲"], page.FindAll(".state-count").Select(x => x.TextContent));
        Assert.DoesNotMatch("[0-9]", page.Find(".state-chart").TextContent);
        Assert.Contains("۱۵", page.Find(".chart-head a[href=cases]").TextContent);
    }

    [Fact]
    public void ABarOfTheChart_IsAsLongAsItsCount_AndOpensTheListItCounts()
    {
        Server.Answer("/api/cases/summary", HttpStatusCode.OK,
            """{"total":15,"byState":[{"state":"Draft","count":4},{"state":"Open","count":8},{"state":"Closed","count":3}]}""");

        IRenderedComponent<Routes> page = Open("/");
        page.WaitForElement(".state-chart a");

        Assert.Equal(["cases?state=Draft", "cases?state=Open", "cases?state=Closed"],
            page.FindAll(".state-chart a").Select(x => x.GetAttribute("href")));
        Assert.Equal("--part:0.5", page.Find("[data-state=Draft] .state-bar").GetAttribute("style"));
        Assert.Equal("--part:1", page.Find("[data-state=Open] .state-bar").GetAttribute("style"));
        Assert.Contains("۵۳٪", page.Find("[data-state=Open]").GetAttribute("aria-label"));

        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[],"nextOffset":null}""");
        Navigation.NavigateTo("/cases?state=Open");
        page.WaitForElement(".filter-summary");
        Assert.Contains("state=Open", Server.Requests.Last(x => x.Path == "/api/cases").Query);
        Assert.Equal("Open", page.Find("#review-state").GetAttribute("value"));

        // The menu leads to the same page without the filter.
        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[],"nextOffset":null}""");
        page.Find(".filter-summary button").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".filter-summary")));
        Assert.Equal("/cases", Path);
        Assert.DoesNotContain("state=", Server.Requests.Last(x => x.Path == "/api/cases").Query);
    }

    [Fact]
    public void AStateTheListDoesNotKnow_IsNotSentToTheServer()
    {
        Server.Answer("/api/cases", HttpStatusCode.OK, """{"items":[],"nextOffset":null}""");

        IRenderedComponent<Routes> page = Open("/cases?state=Secret&readiness=x");

        page.WaitForElement(".state");
        Assert.Equal("?limit=15", Assert.Single(Server.Requests, x => x.Path == "/api/cases").Query);
        Assert.Empty(page.FindAll(".filter-summary"));
    }

    private static string Report(params (string State, int Count)[] counts) => JsonSerializer.Serialize(new
    {
        generatedAt = "2026-12-25T00:00:00Z", counts = counts.Select(x => new { state = x.State, count = x.Count }),
        validAmountRials = (string?)null, items = Array.Empty<object>(), nextOffset = (int?)null,
    });

    /// <summary>A brokerage session; without claims and payments it is an operator's.</summary>
    private IRenderedComponent<Routes> Brokerage(bool broker, int unread = 0)
    {
        Server.CanReadMemberNav = false;
        Server.Answer("/api/cases/summary", HttpStatusCode.OK, """{"total":3,"byState":[{"state":"Draft","count":3}]}""");
        Server.Answer("/api/notifications/unread-count", HttpStatusCode.OK, $$"""{"unreadCount":{{unread}}}""");
        Server.Answer("/api/notifications/unread-count", HttpStatusCode.OK, $$"""{"unreadCount":{{unread}}}""");
        Server.Answer("/api/reports/cases", HttpStatusCode.OK, Report(("Draft", 3)));
        Server.Answer("/api/reports/assessments", HttpStatusCode.OK, Report(("Active", 6), ("Submitted", 2)));
        foreach (string kind in new[] { "referrals", "payments" })
        {
            if (broker)
            {
                Server.Answer("/api/reports/" + kind, HttpStatusCode.OK, kind == "payments"
                    ? Report(("Discrepancy", 1), ("Valid", 9)) : Report(("Accepted", 5), ("RequiresCorrection", 4)));
            }
            else
            {
                Server.Answer("/api/reports/" + kind, HttpStatusCode.Forbidden, ScriptedServer.Problem(403, "permission_denied"));
            }
        }

        return Open("/");
    }

    private static string[] Waiting(IRenderedComponent<Routes> page) =>
        [.. page.FindAll(".waiting a").Select(x => x.GetAttribute("href")!)];

    [Fact]
    public void ABroker_FirstSeesTheMoneyAndTheAnswersThatWaitForThem()
    {
        Server.Unreviewed = 7;

        IRenderedComponent<Routes> page = Brokerage(broker: true, unread: 12);

        page.WaitForElement(".waiting-lead");
        Assert.Equal(["reports?view=payments&state=Discrepancy", "reports?view=referrals&state=RequiresCorrection",
            "reports?view=assessments&state=Submitted", "cases?state=Draft", "cases/review?readiness=NotConfirmed", "notifications"], Waiting(page));
        Assert.Equal(["۱", "۴", "۲", "۳", "۷", "۱۲"], page.FindAll(".waiting-count").Select(x => x.TextContent));
        // It is the first section under the title, and the chart follows it.
        Assert.NotNull(page.Find(".dashboard > .waiting:first-child + .dashboard-columns .state-chart"));
    }

    [Fact]
    public void AnEmptyList_SaysWhatItDoesNotCount()
    {
        Server.CanReadMemberNav = false;
        Server.Answer("/api/cases/summary", HttpStatusCode.OK, """{"total":1,"byState":[{"state":"Closed","count":1}]}""");
        Server.Answer("/api/intakes", HttpStatusCode.OK, """{"items":[]}""");
        foreach (string kind in new[] { "cases", "assessments", "referrals", "payments" })
        {
            Server.Answer("/api/reports/" + kind, HttpStatusCode.OK, Report());
        }

        IRenderedComponent<Routes> page = Open("/");

        page.WaitForElement(".waiting-clear");
        Assert.Contains("در پرونده‌ها", page.Find(".waiting-clear").TextContent);
        Assert.Equal(["intakes"], Waiting(page));
        Assert.Equal("?probe=true", Assert.Single(Server.Requests, x => x.Path == "/api/intakes").Query);
    }

    /// <summary>The number comes from the count; the queue itself, whose reading is recorded, is only probed.</summary>
    [Theory]
    [InlineData(3)]
    [InlineData(0)]
    public void HandedOverAccidents_AreCounted_WithoutReadingTheQueue(int waiting)
    {
        Server.CanReadMemberNav = false;
        Server.Answer("/api/cases/summary", HttpStatusCode.OK, """{"total":1,"byState":[{"state":"Closed","count":1}]}""");
        Server.Answer("/api/intakes", HttpStatusCode.OK, """{"items":[]}""");
        Server.Answer("/api/intakes/summary", HttpStatusCode.OK, $$"""{"waiting":{{waiting}}}""");
        foreach (string kind in new[] { "cases", "assessments", "referrals", "payments" })
        {
            Server.Answer("/api/reports/" + kind, HttpStatusCode.OK, Report());
        }

        IRenderedComponent<Routes> page = Open("/");

        page.WaitForElement(waiting > 0 ? ".waiting-lead" : ".waiting-clear");
        Assert.Equal(waiting > 0 ? ["intakes"] : [], Waiting(page));
        if (waiting > 0)
        {
            Assert.Equal("۳", page.Find(".waiting-lead .waiting-count").TextContent);
        }

        Assert.DoesNotContain("در این شمار نیست", page.Find(".waiting").TextContent);
        Assert.Equal("?probe=true", Assert.Single(Server.Requests, x => x.Path == "/api/intakes").Query);
    }

    [Fact]
    public void AnOperator_FirstSeesTheReview_AndNoWorkOfABroker()
    {
        Server.Unreviewed = 7;

        IRenderedComponent<Routes> page = Brokerage(broker: false);

        page.WaitForElement(".waiting-lead");
        Assert.Equal(["cases/review?readiness=NotConfirmed", "cases?state=Draft"], Waiting(page));
    }

    [Fact]
    public void WorkThatCouldNotBeRead_IsNeverCalledNothing()
    {
        Server.CanReadMemberNav = false;
        Server.Answer("/api/cases/summary", HttpStatusCode.OK, """{"total":0,"byState":[]}""");
        foreach (string kind in new[] { "cases", "assessments", "referrals", "payments" })
        {
            Server.Answer("/api/reports/" + kind, HttpStatusCode.ServiceUnavailable, ScriptedServer.Problem(503, "dependency_unavailable"));
            Server.Answer("/api/reports/" + kind, HttpStatusCode.OK, Report());
        }

        IRenderedComponent<Routes> page = Open("/");

        page.WaitForElement(".waiting [role=alert] button");
        Assert.Empty(page.FindAll(".waiting-clear"));
        page.Find(".waiting [role=alert] button").Click();
        page.WaitForElement(".waiting-clear");
        Assert.Empty(page.FindAll(".waiting [role=alert], .waiting a"));
        // An empty brokerage is shown the road and the way to its first case, once.
        Assert.Equal(5, page.FindAll(".first-case .step").Count);
        Assert.Single(page.FindAll("a[href='cases/new']"));
        Assert.Empty(page.FindAll(".metric"));
    }

    [Fact]
    public void TheInsurersQueue_FollowsItsLink_AndTheMenuOpensItWhole()
    {
        const string queue = "/api/insurer/claim-referrals";
        Server.CanReadCaseNav = Server.CanReadMemberNav = false;
        Server.CanReadReferralNav = true;
        Server.Answer(queue, HttpStatusCode.OK, """{"items":[],"nextOffset":null}""");
        Server.Answer(queue, HttpStatusCode.OK, """{"items":[],"nextOffset":null}""");

        IRenderedComponent<Routes> page = Open("/insurer/claim-referrals?state=UnderReview");
        page.WaitForElement("#referral-state");
        Assert.Contains("state=UnderReview", Assert.Single(Server.Requests, x => x.Path == queue).Query);

        Navigation.NavigateTo("/insurer/claim-referrals");
        page.WaitForAssertion(() => Assert.Equal(2, Server.Requests.Count(x => x.Path == queue)));
        Assert.DoesNotContain("state=", Server.Requests.Last(x => x.Path == queue).Query);
    }

    [Fact]
    public void AReportLink_OpensWithItsState_AndIgnoresAnUnknownOne()
    {
        Server.CanReadMemberNav = false;
        foreach (string kind in new[] { "cases", "assessments", "referrals", "payments" })
        {
            for (int index = 0; index < 4; index++)
            {
                Server.Answer("/api/reports/" + kind, HttpStatusCode.OK, Report(("Discrepancy", 1)));
            }
        }

        IRenderedComponent<Routes> page = Open("/reports?view=payments&state=Discrepancy");
        page.WaitForElement("#report-state");
        Assert.EndsWith("&state=Discrepancy", Server.Requests.Last(x => x.Path == "/api/reports/payments").Query);

        Navigation.NavigateTo("/reports?view=payments&state=Draft");
        page.WaitForAssertion(() => Assert.Equal("?offset=0&limit=20", Server.Requests.Last(x => x.Path == "/api/reports/payments").Query));
    }

    [Fact]
    public void TheReports_ListEveryStateOfTheAnswer()
    {
        Server.Answer(
            "/api/cases/summary",
            HttpStatusCode.OK,
            """{"total":3,"byState":[{"state":"Draft","count":1},{"state":"Open","count":2},{"state":"Closed","count":0}]}""");

        IRenderedComponent<Routes> page = Open("/reports");

        page.WaitForElement("table.table");
        Assert.Equal(3, page.FindAll("tbody tr").Count);
        Assert.Equal(UiText.StateClosed, page.Find("tbody tr:nth-child(3) td").TextContent.Trim());
    }

    [Fact]
    public void ADashboardThatCannotLoad_SaysWhy_AndCanBeRetried()
    {
        Server.Answer("/api/cases/summary", HttpStatusCode.ServiceUnavailable, ScriptedServer.Problem(503, "dependency_unavailable"));
        Server.Answer("/api/cases/summary", HttpStatusCode.OK, """{"total":0,"byState":[]}""");

        IRenderedComponent<Routes> page = Open("/");

        page.WaitForElement("[role=alert]");
        Assert.Contains(UiText.ForProblem("dependency_unavailable"), page.Markup);
        page.Find("#retry").Click();
        page.WaitForAssertion(() => Assert.Contains(UiText.SummaryEmpty, page.Markup));
    }
}
