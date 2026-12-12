using System.Net;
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

        page.WaitForElement("dl.figures");
        string[] figures = [.. page.FindAll(".figure dd").Select(x => x.TextContent)];
        Assert.Equal(["۱۵", "۴", "۹", "۲"], figures);
        Assert.DoesNotMatch("[0-9]", page.Find("dl.figures").TextContent);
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
