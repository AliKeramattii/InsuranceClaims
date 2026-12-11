using System.Net;
using Bunit;
using InsuranceClaims.Client.Resources;
using Xunit;

namespace InsuranceClaims.Client.Tests;

public sealed class SignInPageTests : ClientTestContext
{
    private const string SignInPath = "/api/auth/staff/sign-in";
    private const string OtpPath = "/api/auth/staff/otp";

    [Fact]
    public void TheForm_IsPersian_AndItsFieldsAreLabelled()
    {
        IRenderedComponent<Routes> page = Open("/sign-in");

        Assert.Equal(UiText.SignInTitle, page.Find("h1").TextContent);
        Assert.Equal(UiText.LoginIdentifier, page.Find("label[for=login]").TextContent);
        Assert.Equal("password", page.Find("#password").GetAttribute("type"));
        Assert.Equal("current-password", page.Find("#password").GetAttribute("autocomplete"));
        Assert.Contains(UiText.BrandPlaceholder, page.Markup);
        // The interface neither knows nor suggests the Development stand-in value.
        Assert.Equal(string.Empty, page.Find("#captcha").GetAttribute("value") ?? string.Empty);
        Assert.DoesNotContain("dev-captcha", page.Markup);
    }

    [Fact]
    public void PasswordThenCode_SignsIn_AndReturnsToTheAskedPage()
    {
        Server.Answer(SignInPath, HttpStatusCode.Accepted, """{"expiresAt":"2030-01-01T00:00:00Z"}""");
        Server.Answer(OtpPath, HttpStatusCode.NoContent, signsIn: true);
        IRenderedComponent<Routes> page = Open("/sign-in?returnUrl=%2Fcases");

        Submit(page);
        page.WaitForElement("#code-form");
        Assert.Empty(page.FindAll("#password"));

        // Typed on a Persian keyboard.
        page.Find("#code").Input("۱۲۳۴۵۶");
        page.Find("#code-form").Submit();

        page.WaitForAssertion(() => Assert.Equal("/cases", Path));
        page.WaitForAssertion(() => Assert.Equal(UiText.NavCases, page.Find("h1").TextContent));
        Sent[] posts = [.. Server.Posts];
        Assert.Equal([SignInPath, OtpPath], posts.Select(x => x.Path));
        Assert.All(posts, x => Assert.Equal("synthetic-csrf", x.CsrfToken));
        Assert.Contains("\"123456\"", posts[1].Body);
    }

    [Fact]
    public void ASignInWithoutACode_GoesStraightIn()
    {
        Server.Answer(SignInPath, HttpStatusCode.NoContent, signsIn: true);
        IRenderedComponent<Routes> page = Open("/sign-in");

        Submit(page);

        page.WaitForAssertion(() => Assert.Equal("/", Path));
        page.WaitForElement("#sign-out");
    }

    [Theory]
    [InlineData("https://elsewhere.invalid/")]
    [InlineData("//elsewhere.invalid/")]
    [InlineData("/\\elsewhere.invalid")]
    public void AReturnAddressOutsideTheSite_IsIgnored(string returnUrl)
    {
        Server.Answer(SignInPath, HttpStatusCode.NoContent, signsIn: true);
        IRenderedComponent<Routes> page = Open("/sign-in?returnUrl=" + Uri.EscapeDataString(returnUrl));

        Submit(page);

        page.WaitForElement("#sign-out");
        Assert.Equal("localhost", new Uri(Navigation.Uri).Host);
        Assert.Equal("/", Path);
    }

    [Theory]
    [InlineData(401, "invalid_credentials")]
    [InlineData(400, "captcha_rejected")]
    [InlineData(429, "rate_limited")]
    [InlineData(429, "otp_temporarily_locked")]
    [InlineData(503, "authentication_unavailable")]
    public void ARefusal_ShowsItsPersianMessage_AndTheTraceId_ButNothingInternal(int status, string code)
    {
        Server.Answer(SignInPath, (HttpStatusCode)status, ScriptedServer.Problem(status, code));
        IRenderedComponent<Routes> page = Open("/sign-in");

        Submit(page);

        page.WaitForElement("[role=alert]");
        string alert = page.Find("[role=alert]").TextContent;
        Assert.Contains(UiText.ForProblem(code), alert);
        Assert.NotEqual(UiText.ForProblem("unknown"), UiText.ForProblem(code));
        Assert.Contains("synthetic-trace-1", alert);
        Assert.DoesNotContain(code, alert);
        Assert.DoesNotContain("Synthetic title", page.Markup);
        Assert.DoesNotContain("urn:", page.Markup);
    }

    [Fact]
    public void AnUnexpectedAnswer_ShowsOnlyTheGeneralMessage()
    {
        Server.Answer(SignInPath, HttpStatusCode.InternalServerError, "System.Exception: internal detail at Line 42");
        IRenderedComponent<Routes> page = Open("/sign-in");

        Submit(page);

        page.WaitForElement("[role=alert]");
        Assert.Contains(UiText.ForProblem("unknown"), page.Find("[role=alert]").TextContent);
        Assert.DoesNotContain("internal detail", page.Markup);
    }

    [Fact]
    public void WithoutAConnection_SaysSo_WithoutDetail()
    {
        IRenderedComponent<Routes> page = Open("/sign-in");
        Server.Unreachable = true;

        Submit(page);

        page.WaitForElement("[role=alert]");
        Assert.Contains(UiText.ForProblem("network"), page.Find("[role=alert]").TextContent);
        Assert.DoesNotContain("internal detail", page.Markup);
    }

    [Fact]
    public void SeveralMemberships_AreOffered_AndTheChosenOneIsSent()
    {
        Guid second = Guid.NewGuid();
        Server.Answer(
            SignInPath,
            HttpStatusCode.Conflict,
            $$"""{"code":"membership_selection_required","status":409,"memberships":[{"membershipId":"{{Guid.NewGuid()}}","organizationName":"Synthetic one"},{"membershipId":"{{second}}","organizationName":"Synthetic two"}]}""");
        Server.Answer(SignInPath, HttpStatusCode.Accepted, """{"expiresAt":"2030-01-01T00:00:00Z"}""");
        IRenderedComponent<Routes> page = Open("/sign-in");

        Submit(page);
        page.WaitForElement("input[type=radio]");
        Assert.Contains("Synthetic two", page.Markup);
        page.Find($"input[value='{second}']").Change(second.ToString());
        page.Find("#credentials-form").Submit();

        page.WaitForElement("#code-form");
        Assert.Contains(second.ToString(), Server.Posts.Last().Body);
    }

    [Fact]
    public void MissingFields_AreAskedFor_WithoutCallingTheServer()
    {
        IRenderedComponent<Routes> page = Open("/sign-in");

        page.Find("#credentials-form").Submit();

        Assert.Contains(UiText.RequiredFields, page.Find("[role=alert]").TextContent);
        Assert.Empty(Server.Posts);
    }

    [Fact]
    public void AWrongCode_StaysOnTheCodeStep_AndMayBeAbandoned()
    {
        Server.Answer(SignInPath, HttpStatusCode.Accepted, """{"expiresAt":"2030-01-01T00:00:00Z"}""");
        Server.Answer(OtpPath, HttpStatusCode.Unauthorized, ScriptedServer.Problem(401, "otp_rejected"));
        IRenderedComponent<Routes> page = Open("/sign-in");
        Submit(page);
        page.WaitForElement("#code-form");

        page.Find("#code").Input("12ab");
        page.Find("#code-form").Submit();
        Assert.Contains(UiText.OtpFormat, page.Find("[role=alert]").TextContent);

        page.Find("#code").Input("000000");
        page.Find("#code-form").Submit();
        page.WaitForAssertion(() =>
            Assert.Contains(UiText.ForProblem("otp_rejected"), page.Find("[role=alert]").TextContent));

        page.Find("#start-over").Click();
        Assert.NotEmpty(page.FindAll("#credentials-form"));
        Assert.Equal(string.Empty, page.Find("#password").GetAttribute("value") ?? string.Empty);
    }

    private IRenderedComponent<Routes> Open(string address)
    {
        Navigation.NavigateTo(address);
        IRenderedComponent<Routes> page = Render<Routes>();
        page.WaitForElement("#credentials-form");
        return page;
    }

    private static void Submit(IRenderedComponent<Routes> page)
    {
        page.Find("#login").Input("synthetic@example.invalid");
        page.Find("#password").Input("Synthetic-component-password");
        page.Find("#captcha").Input("synthetic-captcha");
        page.Find("#credentials-form").Submit();
    }
}
