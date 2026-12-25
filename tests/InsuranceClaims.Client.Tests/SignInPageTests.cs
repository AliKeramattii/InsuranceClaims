using System.Net;
using Bunit;
using InsuranceClaims.Client.Resources;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace InsuranceClaims.Client.Tests;

public sealed class SignInPageTests : ClientTestContext
{
    private const string SignInPath = "/api/auth/staff/sign-in";
    private const string OtpPath = "/api/auth/staff/otp";
    private const string SessionPath = "/api/auth/session";

    [Fact]
    public void TheForm_IsPersian_AndItsFieldsAreLabelled()
    {
        IRenderedComponent<Routes> page = Open("/sign-in");

        Assert.Equal(UiText.SignInTitle, page.Find("h1").TextContent);
        Assert.Equal(UiText.LoginIdentifier, page.Find("label[for=login]").TextContent);
        Assert.Equal("ltr", page.Find("#login").GetAttribute("dir"));
        Assert.Equal("password", page.Find("#password").GetAttribute("type"));
        Assert.Equal("current-password", page.Find("#password").GetAttribute("autocomplete"));
        Assert.Contains(UiText.BrandPlaceholder, page.Markup);
        // The interface neither knows nor suggests the Development stand-in value.
        Assert.Equal(string.Empty, page.Find("#captcha").GetAttribute("value") ?? string.Empty);
        Assert.DoesNotContain("dev-captcha", page.Markup);
        Assert.Empty(page.FindAll("[role=alert]"));
        Assert.Single(Server.Requests, x => x.Path == SessionPath);
    }

    [Theory]
    [InlineData("123456")]
    [InlineData("۱۲۳۴۵۶")]
    [InlineData("١٢٣٤٥٦")]
    public void PasswordThenCode_SignsIn_AndReturnsToTheAskedPage(string digits)
    {
        Server.Answer(SignInPath, HttpStatusCode.Accepted, """{"expiresAt":"2030-01-01T00:00:00Z"}""");
        Server.Answer(OtpPath, HttpStatusCode.NoContent, signsIn: true);
        IRenderedComponent<Routes> page = Open("/sign-in?returnUrl=%2Fcases");

        Submit(page);
        page.WaitForElement("#code-form");
        Assert.Empty(page.FindAll("#password"));

        Assert.Single(page.FindAll("#code-form input"));
        Assert.Equal(UiText.OtpCode, page.Find("label[for=code]").TextContent);
        Assert.Equal("one-time-code", page.Find("#code").GetAttribute("autocomplete"));
        Assert.Equal("numeric", page.Find("#code").GetAttribute("inputmode"));
        page.Find("#code").Input(digits);
        Assert.Equal(PersianDigits.Of(123456), string.Concat(page.FindAll(".signin-code-slots[aria-hidden=true] span")
            .Select(cell => cell.TextContent)));
        page.Find("#code-form").Submit();

        page.WaitForAssertion(() => Assert.Equal("/cases", Path));
        page.WaitForAssertion(() => Assert.Equal(UiText.NavCases, page.Find("h1").TextContent));
        Sent[] posts = [.. Server.Posts];
        Assert.Equal([SignInPath, OtpPath], posts.Select(x => x.Path));
        Assert.All(posts, x => Assert.Equal("synthetic-csrf", x.CsrfToken));
        Assert.Contains("\"123456\"", posts[1].Body);
        Assert.Equal(2, Server.Requests.Count(x => x.Path == SessionPath));
    }

    [Fact]
    public void ARefusedSession_ShowsAccessDenied_AndRetryChecksOnlyTheSession()
    {
        Server.Answer(SessionPath, HttpStatusCode.Forbidden, ScriptedServer.Problem(403, "membership_inactive"));
        IRenderedComponent<Routes> page = Open("/sign-in");

        string alert = page.Find("[role=alert]").TextContent;
        Assert.Contains(UiText.ForProblem("access_denied"), alert);
        Assert.Contains("synthetic-trace-1", alert);
        Assert.Single(Server.Requests, x => x.Path == SessionPath);

        page.Find("#retry-session").Click();

        page.WaitForElement("#credentials-form");
        Assert.Empty(page.FindAll("[role=alert], #retry-session"));
        Assert.Equal(2, Server.Requests.Count(x => x.Path == SessionPath));
        Assert.Empty(Server.Posts);
    }

    [Fact]
    public void ASessionNetworkFailure_CanBeRetried()
    {
        Server.Unreachable = true;
        IRenderedComponent<Routes> page = Open("/sign-in");

        Assert.Contains(UiText.ForProblem("network"), page.Find("[role=alert]").TextContent);
        Assert.Single(Server.Requests, x => x.Path == SessionPath);

        Server.Unreachable = false;
        page.Find("#retry-session").Click();
        page.WaitForElement("#credentials-form");
        Assert.Empty(page.FindAll("[role=alert]"));
        Assert.Equal(2, Server.Requests.Count(x => x.Path == SessionPath));
        Assert.Empty(Server.Posts);
    }

    [Fact]
    public void ARefusedSessionAfterSignIn_StaysOnTheForm_AndShowsTheRefusal()
    {
        Server.Answer(SessionPath, HttpStatusCode.Unauthorized);
        Server.Answer(SessionPath, HttpStatusCode.Forbidden, ScriptedServer.Problem(403, "membership_inactive"));
        Server.Answer(SignInPath, HttpStatusCode.NoContent);
        IRenderedComponent<Routes> page = Open("/sign-in");

        Submit(page);

        page.WaitForAssertion(() =>
            Assert.Contains(UiText.ForProblem("access_denied"), page.Find("[role=alert]").TextContent));
        Assert.Equal("/sign-in", Path);
        Assert.Single(Server.Posts);
        Assert.Equal(2, Server.Requests.Count(x => x.Path == SessionPath));
        Assert.Empty(page.Find("#password").GetAttribute("value") ?? string.Empty);
    }

    [Theory]
    [InlineData(false, "#credentials-form", SignInPath)]
    [InlineData(true, "#code-form", OtpPath)]
    public async Task ASecondSubmitWhileBusy_DoesNotPostAgain(bool otp, string form, string endpoint)
    {
        Server.Answer(SignInPath, HttpStatusCode.Accepted);
        if (otp)
        {
            Server.Answer(OtpPath, HttpStatusCode.Unauthorized, ScriptedServer.Problem(401, "otp_rejected"));
        }

        IRenderedComponent<Routes> page = Open("/sign-in");
        FillCredentials(page);
        if (otp)
        {
            page.Find("#credentials-form").Submit();
            page.WaitForElement("#code").Input("123456");
        }

        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Server.WaitForPostResponse = release.Task;
        Task firstSubmit = page.Find(form).TriggerEventAsync("onsubmit", EventArgs.Empty);
        try
        {
            page.WaitForElement(form + " button[type=submit][disabled][aria-busy=true]");
            await page.Find(form).TriggerEventAsync("onsubmit", EventArgs.Empty);
            Assert.Single(Server.Posts, x => x.Path == endpoint);
        }
        finally
        {
            release.TrySetResult();
            await firstSubmit;
        }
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
    public void ChoosingAnOrganization_FoldsTheAccountAway_AndItCanBeChanged()
    {
        Server.Answer(
            SignInPath,
            HttpStatusCode.Conflict,
            $$"""{"code":"membership_selection_required","status":409,"memberships":[{"membershipId":"{{Guid.NewGuid()}}","organizationName":"Synthetic one"}]}""");
        IRenderedComponent<Routes> page = Open("/sign-in");
        Assert.Empty(page.FindAll(".signin-account, .field[hidden]"));

        Submit(page);
        page.WaitForElement("input[type=radio]");
        Assert.Equal(UiText.SignInOrganizationTitle, page.Find("h1").TextContent);
        Assert.Equal(page.Find("#login").GetAttribute("value"), page.Find(".signin-account bdi").TextContent);
        // Folded, not lost: the two fields still hold what the next request sends.
        Assert.Equal(["login", "password"], page.FindAll(".field[hidden] input").Select(x => x.Id));

        page.Find("#change-account").Click();
        Assert.Equal(UiText.SignInTitle, page.Find("h1").TextContent);
        Assert.Empty(page.FindAll("input[name=membership], .signin-account, .field[hidden]"));
        Assert.Single(Server.Posts);
    }

    [Fact]
    public void AKeyboardThatWouldSpoilThePassword_IsPointedOut_AndNothingIsRefused()
    {
        IRenderedComponent<Routes> page = Open("/sign-in");
        Assert.Empty(page.Find("#password-keyboard").TextContent.Trim());

        page.Find("#password").KeyDown(new KeyboardEventArgs { Key = "A" });
        Assert.Equal(UiText.PasswordCapsLock, page.Find("#password-keyboard").TextContent.Trim());
        page.Find("#password").KeyDown(new KeyboardEventArgs { Key = "A", ShiftKey = true });
        Assert.Empty(page.Find("#password-keyboard").TextContent.Trim());

        page.Find("#password").Input("\u0634\u0633");
        Assert.Equal(UiText.PasswordPersianKeyboard, page.Find("#password-keyboard").TextContent.Trim());
        Assert.Null(page.Find("#password").GetAttribute("aria-invalid"));
        Assert.Empty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void TheRulesOfANewPassword_AreTickedWhileItIsTyped()
    {
        Server.Answer(SignInPath, HttpStatusCode.Accepted, """{"expiresAt":"2030-01-01T00:00:00Z","passwordChangeRequired":true}""");
        IRenderedComponent<Routes> page = Open("/sign-in");
        Submit(page);
        page.WaitForElement("#new-password");
        Assert.Equal("new-password-rules", page.Find("#new-password").GetAttribute("aria-describedby"));
        Assert.Equal([false, false], Met());

        page.Find("#new-password").Input("Synthetic-chosen-1");
        Assert.Equal([true, false], Met());
        page.Find("#new-password-again").Input("Synthetic-chosen-1");
        Assert.Equal([true, true], Met());

        // Said in words too, not only with a tick.
        bool[] Met() => [.. page.FindAll("#new-password-rules li").Select(x => x.TextContent.Contains(UiText.NewPasswordRuleMet))];
    }

    [Theory]
    [InlineData("/sign-in", false)]
    [InlineData("/sign-in?platform=true", true)]
    public void TheHeading_SaysWhoseSignInThisIs_BesideTheRoadOfACase(string address, bool platform)
    {
        IRenderedComponent<Routes> page = Open(address);

        Assert.Equal(platform ? UiText.SignInPlatformTitle : UiText.SignInTitle, page.Find("h1").TextContent);
        Assert.Equal(
            [UiText.RouteRegister, UiText.RouteReview, UiText.RouteAssess, UiText.RouteClaim, UiText.RouteClose],
            page.FindAll(".signin-brand ol strong").Select(x => x.TextContent));
        Assert.Equal("true", page.Find(".case-route svg").GetAttribute("aria-hidden"));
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
        Assert.Equal("true", page.Find("#code").GetAttribute("aria-invalid"));
        Assert.Contains("signin-validation", page.Find("#code").GetAttribute("aria-describedby"));
        Assert.DoesNotContain(Server.Posts, x => x.Path == OtpPath);

        page.Find("#code").Input("000000");
        Assert.Null(page.Find("#code").GetAttribute("aria-invalid"));
        page.Find("#code-form").Submit();
        page.WaitForAssertion(() =>
            Assert.Contains(UiText.ForProblem("otp_rejected"), page.Find("[role=alert]").TextContent));

        page.Find("#start-over").Click();
        Assert.NotEmpty(page.FindAll("#credentials-form"));
        Assert.Equal(string.Empty, page.Find("#password").GetAttribute("value") ?? string.Empty);
    }

    [Fact]
    public void ATemporaryPassword_IsReplacedWithTheCode_AndThenTheFormAsksForTheNewOne()
    {
        const string passwordPath = "/api/auth/staff/password";
        Server.Answer(SignInPath, HttpStatusCode.Accepted, """{"expiresAt":"2030-01-01T00:00:00Z","passwordChangeRequired":true}""");
        Server.Answer(passwordPath, HttpStatusCode.BadRequest, ScriptedServer.Problem(400, "password_unchanged"));
        Server.Answer(passwordPath, HttpStatusCode.NoContent);
        IRenderedComponent<Routes> page = Open("/sign-in");
        Submit(page);

        page.WaitForElement("#new-password");
        Assert.Equal(UiText.NewPasswordTitle, page.Find("h1").TextContent);
        Assert.Equal("new-password", page.Find("#new-password").GetAttribute("autocomplete"));
        page.Find("#code").Input("123456");
        Choose("Elevenchars", "Elevenchars");
        Assert.Contains(UiText.NewPasswordLength, page.Find("[role=alert]").TextContent);
        Choose("Synthetic-chosen-1", "Synthetic-chosen-2");
        Assert.Contains(UiText.NewPasswordMismatch, page.Find("[role=alert]").TextContent);
        Assert.Equal("true", page.Find("#new-password").GetAttribute("aria-invalid"));
        Assert.DoesNotContain(Server.Posts, x => x.Path == passwordPath);

        Choose("Synthetic-temporary", "Synthetic-temporary");
        page.WaitForAssertion(() =>
            Assert.Contains(UiText.ForProblem("password_unchanged"), page.Find("[role=alert]").TextContent));
        Choose("Synthetic-chosen-1", "Synthetic-chosen-1");

        page.WaitForElement("#credentials-form");
        Assert.Contains(UiText.NewPasswordSaved, page.Markup);
        Assert.Equal(string.Empty, page.Find("#password").GetAttribute("value") ?? string.Empty);
        Assert.DoesNotContain("Synthetic-chosen-1", page.Markup);
        Assert.DoesNotContain(Server.Posts, x => x.Path == OtpPath);
        Assert.Equal("""{"code":"123456","newPassword":"Synthetic-chosen-1"}""", Server.Posts.Last().Body);

        void Choose(string first, string second)
        {
            page.Find("#new-password").Input(first);
            page.Find("#new-password-again").Input(second);
            page.Find("#code-form").Submit();
        }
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
        FillCredentials(page);
        page.Find("#credentials-form").Submit();
    }

    private static void FillCredentials(IRenderedComponent<Routes> page)
    {
        page.Find("#login").Input("synthetic@example.invalid");
        page.Find("#password").Input("Synthetic-component-password");
        page.Find("#captcha").Input("synthetic-captcha");
    }
}
