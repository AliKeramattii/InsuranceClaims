using System.Net;
using Bunit;
using InsuranceClaims.Client.Components;
using InsuranceClaims.Client.Resources;
using Xunit;

namespace InsuranceClaims.Client.Tests;

/// <summary>The server's own question in the two forms that ask it. The sums themselves are the server's matter.</summary>
public sealed class CaptchaTests : ClientTestContext
{
    private const string CaptchaPath = "/api/auth/staff/captcha";
    private const string SignInPath = "/api/auth/staff/sign-in";
    private const string First = "حاصل جمع ۷ و ۵ چند است؟";
    private const string Second = "حاصل جمع ۲ و ۴ چند است؟";

    private void Ask(string id, string question) => Server.Answer(CaptchaPath, HttpStatusCode.OK,
        $$"""{"challengeId":"{{id}}","question":"{{question}}","expiresAt":"2030-01-01T00:00:00Z"}""");

    [Fact]
    public void TheQuestion_IsTheLabelOfANumericField()
    {
        Ask("first", First);
        IRenderedComponent<Routes> page = Open();

        Assert.Equal(First, page.Find("label[for=captcha]").TextContent);
        Assert.Equal("numeric", page.Find("#captcha").GetAttribute("inputmode"));
        Assert.Equal("off", page.Find("#captcha").GetAttribute("autocomplete"));
        Assert.Equal("captcha-help", page.Find("#captcha").GetAttribute("aria-describedby"));
        Assert.Equal(UiText.CaptchaHelp, page.Find("#captcha-help").TextContent);
        Sent asked = Assert.Single(Server.CaptchaRequests);
        Assert.Equal("""{"action":"signin"}""", asked.Body);
        Assert.Equal("synthetic-csrf", asked.CsrfToken);
    }

    [Theory]
    [InlineData("12")]
    [InlineData("۱۲")]
    [InlineData("١٢")]
    public void WhatIsTyped_IsSentWithTheReference_AsItIs(string typed)
    {
        Ask("first", First);
        Server.Answer(SignInPath, HttpStatusCode.Accepted, """{"expiresAt":"2030-01-01T00:00:00Z"}""");
        IRenderedComponent<Routes> page = Open();

        Submit(page, typed);

        page.WaitForElement("#code-form");
        using var body = System.Text.Json.JsonDocument.Parse(Server.Posts.Single().Body);
        Assert.Equal("first." + typed, body.RootElement.GetProperty("captchaResponse").GetString());
    }

    [Theory]
    [InlineData(400, "captcha_rejected")]
    [InlineData(401, "invalid_credentials")]
    [InlineData(429, "rate_limited")]
    [InlineData(503, "authentication_unavailable")]
    public void AfterAnyRefusal_ANewQuestionIsAsked_AndSaid(int status, string code)
    {
        Ask("first", First);
        Ask("second", Second);
        Server.Answer(SignInPath, (HttpStatusCode)status, ScriptedServer.Problem(status, code));
        Server.Answer(SignInPath, HttpStatusCode.Accepted, """{"expiresAt":"2030-01-01T00:00:00Z"}""");
        IRenderedComponent<Routes> page = Open();

        Submit(page, "12");

        page.WaitForAssertion(() => Assert.Equal(Second, page.Find("label[for=captcha]").TextContent));
        Assert.Equal(string.Empty, page.Find("#captcha").GetAttribute("value") ?? string.Empty);
        Assert.Contains(UiText.ForProblem(code), page.Find("[role=alert]").TextContent);
        Assert.Contains(page.FindAll("[role=status]"), x => x.TextContent == UiText.CaptchaRenewed + " " + Second);
        page.Find("#captcha").Input("6");
        page.Find("#credentials-form").Submit();

        page.WaitForElement("#code-form");
        Assert.Contains("second.6", Server.Posts.Last().Body);
    }

    [Fact]
    public void ChoosingAMembership_AsksAgain_SinceAnAnswerIsGoodOnce()
    {
        Ask("first", First);
        Ask("second", Second);
        Server.Answer(SignInPath, HttpStatusCode.Conflict,
            $$"""{"code":"membership_selection_required","memberships":[{"membershipId":"{{Guid.NewGuid()}}","organizationName":"A"},{"membershipId":"{{Guid.NewGuid()}}","organizationName":"B"}]}""");
        IRenderedComponent<Routes> page = Open();

        Submit(page, "12");

        page.WaitForAssertion(() => Assert.Equal(Second, page.Find("label[for=captcha]").TextContent));
        Assert.Equal(2, page.FindAll("input[name=membership]").Count);
    }

    [Fact]
    public void ClearingTheField_KeepsTheQuestion_AndAnEmptyOneIsMarked()
    {
        Ask("first", First);
        IRenderedComponent<Routes> page = Open();

        page.Find("#captcha").Input("1");
        page.Find("#captcha").Input("");
        page.Find("#credentials-form").Submit();

        Assert.Equal(First, page.Find("label[for=captcha]").TextContent);
        Assert.Equal("true", page.Find("#captcha").GetAttribute("aria-invalid"));
        Assert.Equal("captcha-help captcha-error", page.Find("#captcha").GetAttribute("aria-describedby"));
        Assert.Single(Server.CaptchaRequests);
        Assert.Empty(Server.Posts);
    }

    [Fact]
    public void WhenNoQuestionComes_TheReasonIsSaid_AndItCanBeAskedAgain()
    {
        Server.Answer(CaptchaPath, HttpStatusCode.TooManyRequests, ScriptedServer.Problem(429, "rate_limited"));
        Ask("second", Second);
        Navigation.NavigateTo("/sign-in");
        IRenderedComponent<Routes> page = Render<Routes>();

        page.WaitForElement("#captcha-retry");
        Assert.Contains(UiText.ForProblem("rate_limited"), page.Find("[role=alert]").TextContent);
        Assert.Empty(page.FindAll("#captcha"));
        page.Find("#captcha-retry").Click();

        page.WaitForAssertion(() => Assert.Equal(Second, page.Find("label[for=captcha]").TextContent));
        Assert.Empty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void TheCodeForOneAction_AsksItsOwnQuestion_AndANewOneAfterARefusal()
    {
        Ask("first", First);
        Ask("second", Second);
        Server.Answer("/api/auth/fresh-action", HttpStatusCode.BadRequest, ScriptedServer.Problem(400, "captcha_rejected"));
        IRenderedComponent<FreshMfaForm> form = Render<FreshMfaForm>(x => x
            .Add(f => f.Action, new("Case.Close", "\"v1\"", "") { CaseId = Guid.NewGuid() })
            .Add(f => f.SubmitLabel, "Synthetic"));
        form.WaitForAssertion(() => Assert.Equal(First, form.Find("label").TextContent));
        Assert.Equal(form.Find("input").Id, form.Find("label").GetAttribute("for"));

        form.Find("input").Input("۱۲");
        form.Find("button").Click();

        form.WaitForAssertion(() => Assert.Equal(Second, form.Find("label").TextContent));
        Assert.Contains("\"action\":\"fresh\"", Server.CaptchaRequests.First().Body);
        Assert.Contains("first.", Server.Posts.Single().Body);
        Assert.True(form.Find("button").HasAttribute("disabled"));
    }

    private IRenderedComponent<Routes> Open()
    {
        Navigation.NavigateTo("/sign-in");
        IRenderedComponent<Routes> page = Render<Routes>();
        page.WaitForElement("#captcha:not([readonly])");
        return page;
    }

    private static void Submit(IRenderedComponent<Routes> page, string answer)
    {
        page.Find("#login").Input("synthetic@example.invalid");
        page.Find("#password").Input("Synthetic-component-password");
        page.Find("#captcha").Input(answer);
        page.Find("#credentials-form").Submit();
    }
}
