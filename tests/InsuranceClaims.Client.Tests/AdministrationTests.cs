using System.Net;
using System.Text.Json;
using Bunit;
using Xunit;

namespace InsuranceClaims.Client.Tests;

public sealed class AdministrationTests : ClientTestContext
{
    [Fact]
    public void PersonalSignInKeepsTheScopedTokenAndTenantAcrossTheChallenge()
    {
        const string prefix = "/b/test-a/api/auth";
        Server.Answer(prefix + "/session", HttpStatusCode.Unauthorized);
        Server.Answer(prefix + "/antiforgery", HttpStatusCode.OK, """{"headerName":"X-CSRF-TOKEN","token":"scoped"}""");
        Server.Answer(prefix + "/personal/sign-in", HttpStatusCode.Accepted);
        Server.Answer(prefix + "/antiforgery", HttpStatusCode.OK, """{"headerName":"X-CSRF-TOKEN","token":"scoped"}""");
        Server.Answer(prefix + "/personal/otp", HttpStatusCode.NoContent);
        Server.Answer(prefix + "/session", HttpStatusCode.OK, """{"authLevel":"Otp","organizationName":null,"brand":null}""");
        Navigation.NavigateTo("/b/test-a/sign-in?personal=true");
        var page = Render<Routes>(parameters => parameters.Add(x => x.BrandKey, "test-a"));

        page.WaitForElement("#personal-mobile").Change("۰۹۱۲۳۴۵۶۷۸۹");
        page.Find("form").Submit();
        page.WaitForElement("#personal-code").Input("۱۲۳۴۵۶");
        page.Find("form").Submit();

        page.WaitForAssertion(() => Assert.Contains("نشست شخصی شما", page.Markup));
        Sent[] posts = Server.Posts.ToArray();
        Assert.Equal([prefix + "/personal/sign-in", prefix + "/personal/otp"], posts.Select(x => x.Path));
        Assert.All(posts, post => Assert.Equal("scoped", post.CsrfToken));
        using var request = JsonDocument.Parse(posts[1].Body);
        Assert.Equal("09123456789", request.RootElement.GetProperty("mobile").GetString());
        Assert.Equal("123456", request.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public void AFeatureWithOutstandingPrerequisitesOffersOnlyAllowedSettings()
    {
        string id = Guid.Empty.ToString();
        Server.SignedIn = true;
        Server.Answer($"/api/platform/feature-flags/{id}/ExcelReportExport", HttpStatusCode.OK,
            """{"feature":"ExcelReportExport","configured":false,"effective":false,"ready":false,"revision":0}""", eTag: "\"0\"");
        Navigation.NavigateTo($"/platform/features/{id}/ExcelReportExport");
        var page = Render<Routes>();

        page.WaitForAssertion(() => Assert.Contains("خروجی اکسل", page.Find("h1").TextContent));
        page.FindAll("button").Single(button => button.TextContent.Trim() == "ثبت تنظیم قابلیت").Click();

        Assert.NotEmpty(page.FindAll("option[value=off]"));
        Assert.Empty(page.FindAll("option[value=on], option[value=inherit]"));
        Assert.Empty(Server.Posts);
    }

    [Fact]
    public void AReadOnlyBrandHidesMutationControls()
    {
        Server.SignedIn = true;
        Server.Answer("/api/brand", HttpStatusCode.OK,
            """{"draft":null,"previewed":false,"draftReadable":false,"published":null,"actions":{"canManage":false,"canPublish":false}}""",
            eTag: "\"0\"");
        Server.Answer("/api/brand/history", HttpStatusCode.OK, """{"items":[],"nextBeforeVersion":null}""");
        Navigation.NavigateTo("/settings");
        var page = Render<Routes>();

        page.WaitForAssertion(() => Assert.Contains("تاریخچهٔ انتشار", page.Markup));
        Assert.Empty(page.FindAll("input[type=color]"));
        Assert.DoesNotContain("بازنشانی", page.Markup);
    }

    /// <summary>A part that does not exist still has the page's heading, which the focus lands on, and a way on.</summary>
    [Theory]
    [InlineData("/administration/unknown", "administration")]
    [InlineData("/platform/unknown", "platform")]
    public void AnUnknownManagementPart_HasOneHeading_AndAWayOn(string address, string way)
    {
        Server.SignedIn = true;
        Navigation.NavigateTo(address);
        var page = Render<Routes>();

        page.WaitForElement(".page-state");
        Assert.Contains("پیدا نشد", Assert.Single(page.FindAll("h1")).TextContent);
        Assert.Equal(way, page.Find(".page-state a").GetAttribute("href"));
    }

    [Fact]
    public void AnEmptyManagementList_SaysThatNothingIsRecorded()
    {
        Server.SignedIn = true;
        Server.Answer("/api/organization/domains", HttpStatusCode.OK, """{"items":[],"nextOffset":null}""");
        Navigation.NavigateTo("/administration/domains");
        var page = Render<Routes>();

        Assert.Equal("هنوز موردی ثبت نشده است", page.WaitForElement(".state h2").TextContent);
        Assert.Equal("administration", page.Find(".page-back").GetAttribute("href"));
    }
}
