using System.Net;
using Bunit;
using InsuranceClaims.Client.Resources;
using Xunit;

namespace InsuranceClaims.Client.Tests;

/// <summary>Another code from the interface: when it is offered, what is sent, and what each refusal leaves on the screen.</summary>
public sealed class ResendCodeTests : ClientTestContext
{
    private const string SignInPath = "/api/auth/staff/sign-in";
    private const string ResendPath = "/api/auth/staff/resend";
    private const string PersonalPrefix = "/b/test-a/api/auth";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>A code of five minutes; another may follow after <paramref name="wait"/> seconds.</summary>
    private static string Sent(int wait, string more = "") =>
        $$"""{"expiresAt":"2030-01-01T00:05:00Z","resendAt":"{{new DateTime(2030, 1, 1).AddSeconds(wait):yyyy-MM-ddTHH:mm:ss}}Z"{{more}}}""";

    private const string Phone = ",\"maskedPhone\":\"0912***4567\"";

    private IRenderedComponent<Routes> AtTheCode(string answer)
    {
        Server.Answer(SignInPath, HttpStatusCode.Accepted, answer);
        Navigation.NavigateTo("/sign-in");
        IRenderedComponent<Routes> page = Render<Routes>();
        page.WaitForElement("#login").Input("synthetic@example.invalid");
        page.Find("#password").Input("Synthetic-component-password");
        page.Find("#captcha").Input("synthetic-captcha");
        page.Find("#credentials-form").Submit();
        page.WaitForElement("#code-form");
        return page;
    }

    [Fact]
    public void TheWait_CountsDownInPersianDigits_AndThenOffersTheButton()
    {
        IRenderedComponent<Routes> page = AtTheCode(Sent(2, Phone));

        Assert.Equal("۰۹۱۲***۴۵۶۷", page.Find("#code-intro bdi").TextContent);
        Assert.Matches("^۰:۰[۱۲]$", page.Find("[role=timer]").TextContent);
        Assert.Empty(page.FindAll("#resend-code, #resend-never"));

        page.WaitForElement("#resend-code", Patience);
        Assert.Empty(page.FindAll("[role=timer]"));
        Assert.Contains("اکنون می‌توانید کد تازه بخواهید", page.Find(".signin-resend").TextContent);
        Assert.Single(Server.Posts);
    }

    [Fact]
    public void AMinute_IsShownAsAMinute() =>
        Assert.Matches("^(۱:۰۰|۰:۵۹)$", AtTheCode(Sent(60)).Find("[role=timer]").TextContent);

    [Fact]
    public void AnotherCode_IsAskedForWithoutThePassword_AndEmptiesTheField()
    {
        Server.Answer(ResendPath, HttpStatusCode.Accepted, Sent(60, Phone));
        IRenderedComponent<Routes> page = AtTheCode(Sent(0, Phone));
        page.Find("#code").Input("123");

        page.Find("#resend-code").Click();

        page.WaitForElement(".signin-resent");
        Assert.NotEmpty(page.FindAll("[role=timer]"));
        Assert.Equal(string.Empty, page.Find("#code").GetAttribute("value") ?? string.Empty);
        Sent request = Server.Posts.Last();
        Assert.Equal(ResendPath, request.Path);
        Assert.Equal(string.Empty, request.Body);
        Assert.Equal("synthetic-csrf", request.CsrfToken);
    }

    [Fact]
    public void WhenTheServerOffersNoOther_ThereIsNoButton()
    {
        IRenderedComponent<Routes> page = AtTheCode("""{"expiresAt":"2030-01-01T00:05:00Z"}""");

        Assert.NotEmpty(page.FindAll("#resend-never"));
        Assert.Empty(page.FindAll("#resend-code, [role=timer]"));
        Assert.Equal(UiText.OtpIntro, page.Find("#code-intro").TextContent.Trim());
    }

    [Fact]
    public void WhenThePasswordIsNeededAgain_TheFormGoesBack_AndKeepsTheLogin()
    {
        Server.Answer(ResendPath, HttpStatusCode.Unauthorized, ScriptedServer.Problem(401, "password_required"));
        IRenderedComponent<Routes> page = AtTheCode(Sent(0));

        page.Find("#resend-code").Click();

        page.WaitForElement("#credentials-form");
        Assert.Contains(UiText.ForProblem("password_required"), page.Find("[role=alert]").TextContent);
        Assert.NotEqual(UiText.ForProblem("unknown"), UiText.ForProblem("password_required"));
        Assert.Equal("synthetic@example.invalid", page.Find("#login").GetAttribute("value"));
        Assert.Equal(string.Empty, page.Find("#password").GetAttribute("value") ?? string.Empty);
    }

    [Fact]
    public void ARefusalThatNamesATime_StartsTheCountAgain()
    {
        Server.Answer(ResendPath, HttpStatusCode.TooManyRequests, ScriptedServer.Problem(429, "otp_requested_too_soon"),
            retryAfter: TimeSpan.FromSeconds(42));
        IRenderedComponent<Routes> page = AtTheCode(Sent(0));

        page.Find("#resend-code").Click();

        page.WaitForElement("[role=timer]");
        Assert.Matches("^۰:۴[۱۲]$", page.Find("[role=timer]").TextContent);
        Assert.Contains(PersianDigits.Of(42), page.Find("[role=alert]").TextContent);
        Assert.Empty(page.FindAll(".signin-resent"));
    }

    [Theory]
    [InlineData(429, "otp_temporarily_locked")]
    [InlineData(503, "authentication_unavailable")]
    public void WhenNoCodeIsLeft_TheButtonGoes(int status, string code)
    {
        Server.Answer(ResendPath, (HttpStatusCode)status, ScriptedServer.Problem(status, code));
        IRenderedComponent<Routes> page = AtTheCode(Sent(0));

        page.Find("#resend-code").Click();

        page.WaitForElement("#resend-never");
        Assert.Contains(UiText.ForProblem(code), page.Find("[role=alert]").TextContent);
        Assert.Empty(page.FindAll("#resend-code"));
    }

    [Fact]
    public void TheNewPasswordAlreadyTyped_SurvivesAnotherCode()
    {
        Server.Answer(ResendPath, HttpStatusCode.Accepted, Sent(60, ",\"passwordChangeRequired\":true"));
        IRenderedComponent<Routes> page = AtTheCode(Sent(0, ",\"passwordChangeRequired\":true"));
        page.Find("#new-password").Input("Synthetic-chosen-1");

        page.Find("#resend-code").Click();

        page.WaitForElement(".signin-resent");
        Assert.Equal("Synthetic-chosen-1", page.Find("#new-password").GetAttribute("value"));
    }

    [Fact]
    public void APersonalSignIn_AsksAgainForTheSameNumber()
    {
        Server.Answer(PersonalPrefix + "/session", HttpStatusCode.Unauthorized);
        for (int post = 0; post < 2; post++)
        {
            Server.Answer(PersonalPrefix + "/antiforgery", HttpStatusCode.OK, """{"headerName":"X-CSRF-TOKEN","token":"scoped"}""");
            // The third code of ten minutes waits longer than a code lives.
            Server.Answer(PersonalPrefix + "/personal/sign-in", HttpStatusCode.Accepted, Sent(post == 0 ? 0 : 480));
        }

        Navigation.NavigateTo("/b/test-a/sign-in?personal=true");
        IRenderedComponent<Routes> page = Render<Routes>(x => x.Add(p => p.BrandKey, "test-a"));
        page.WaitForElement("#personal-mobile").Change("09000000000");
        page.Find("form").Submit();

        page.WaitForElement("#resend-code").Click();

        page.WaitForElement(".signin-resent");
        Assert.Matches("^(۸:۰۰|۷:۵۹)$", page.Find("[role=timer]").TextContent);
        Sent[] posts = [.. Server.Posts];
        Assert.Equal(2, posts.Length);
        Assert.Equal(posts[0].Path, posts[1].Path);
        Assert.Equal(posts[0].Body, posts[1].Body);
    }
}
