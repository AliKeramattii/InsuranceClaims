using System.Net;
using Bunit;
using InsuranceClaims.Client.Cases;
using InsuranceClaims.Client.Components;
using InsuranceClaims.Client.Resources;
using Xunit;

namespace InsuranceClaims.Client.Tests;

/// <summary>What every page gets from the shared components (docs/31-UI_DESIGN_SYSTEM.md).</summary>
public sealed class SharedComponentTests : ClientTestContext
{
    [Fact]
    public void EveryCaseState_HasItsOwnWordsAndIcon()
    {
        StatusLook[] looks = [.. CaseLabels.States.Select(StatusCatalog.Case)];

        Assert.Equal(looks.Length, looks.Select(x => x.Label).Distinct().Count());
        // Two states may share a colour, never the icon and the colour together.
        Assert.Equal(looks.Length, looks.Select(x => (x.Tone, x.Icon)).Distinct().Count());
    }

    [Fact]
    public void ABadge_ShowsAnIconAndTheWord_AndAnUnknownStatusStaysNeutral()
    {
        IRenderedComponent<StatusBadge> known = Render<StatusBadge>(x => x.Add(p => p.Look, StatusCatalog.Case("Closed")));
        Assert.Equal("success", known.Find(".status-badge").GetAttribute("data-tone"));
        Assert.NotNull(known.Find(".status-badge svg[aria-hidden=true]"));
        Assert.Equal(UiText.StateClosed, known.Find(".status-badge").TextContent.Trim());

        Assert.Equal("neutral", StatusCatalog.Case("SomethingNew").Tone);
        Assert.Equal(UiText.StateOther, StatusCatalog.Case("SomethingNew").Label);
    }

    [Fact]
    public void TheAppearance_IsThatOfTheDevice_UntilTheBrowserKeepsAChoice()
    {
        IRenderedComponent<ThemeSwitch> untouched = Render<ThemeSwitch>();
        Assert.Equal(["دستگاه", "روشن", "تاریک"], untouched.FindAll("label").Select(x => x.TextContent.Trim()));
        Assert.Equal("system", untouched.Find("input[checked]").GetAttribute("value"));
        Assert.NotEmpty(untouched.Find("legend").TextContent.Trim());

        JSInterop.Setup<string?>("icTheme.get").SetResult("dark");
        IRenderedComponent<ThemeSwitch> kept = Render<ThemeSwitch>();
        kept.WaitForAssertion(() => Assert.Equal("dark", kept.Find("input[checked]").GetAttribute("value")));
    }

    [Fact]
    public void ChoosingAnAppearance_IsKeptByTheBrowser_AndSendsNothing()
    {
        IRenderedComponent<ThemeSwitch> choice = Render<ThemeSwitch>();

        choice.Find("input[value=dark]").Change("dark");

        Assert.Equal("dark", Assert.Single(JSInterop.Invocations["icTheme.set"]).Arguments[0]);
        Assert.Equal("dark", choice.Find("input[checked]").GetAttribute("value"));
        Assert.Empty(Server.Requests);
    }

    [Fact]
    public void ABusyButton_IsDisabled_AndSaysItIsWorking()
    {
        IRenderedComponent<BusyButton> button = Render<BusyButton>(x => x.Add(p => p.Busy, true).AddChildContent("ارسال"));

        Assert.True(button.Find("button").HasAttribute("disabled"));
        Assert.Equal("true", button.Find("button").GetAttribute("aria-busy"));
        Assert.Equal(UiText.Working, button.Find("button").TextContent.Trim());
    }

    [Fact]
    public void PersonalSignIn_ExplainsABadMobileBesideTheField_WithoutCallingTheServer()
    {
        Server.Answer("/b/test-a/api/auth/session", HttpStatusCode.Unauthorized);
        Navigation.NavigateTo("/b/test-a/sign-in?personal=true");
        IRenderedComponent<Routes> page = Render<Routes>(x => x.Add(p => p.BrandKey, "test-a"));

        page.WaitForElement("#personal-mobile").Change("0912");
        page.Find("form").Submit();

        Assert.Equal("true", page.Find("#personal-mobile").GetAttribute("aria-invalid"));
        Assert.Equal("personal-mobile-error", page.Find("#personal-mobile").GetAttribute("aria-describedby"));
        Assert.Contains("یازده رقم", page.Find("#personal-mobile-error").TextContent);
        Assert.Empty(Server.Posts);
    }

    [Fact]
    public void PersonalSignIn_ShowsWhereTheCodeWent_AndLetsTheNumberBeChanged()
    {
        const string prefix = "/b/test-a/api/auth";
        Server.Answer(prefix + "/session", HttpStatusCode.Unauthorized);
        Server.Answer(prefix + "/antiforgery", HttpStatusCode.OK, """{"headerName":"X-CSRF-TOKEN","token":"scoped"}""");
        Server.Answer(prefix + "/personal/sign-in", HttpStatusCode.Accepted);
        Navigation.NavigateTo("/b/test-a/sign-in?personal=true");
        IRenderedComponent<Routes> page = Render<Routes>(x => x.Add(p => p.BrandKey, "test-a"));

        page.WaitForElement("#personal-mobile").Change("09000000000");
        page.Find("form").Submit();

        page.WaitForElement("#personal-code");
        Assert.Equal(PersianDigits.Of("09000000000"), page.Find(".signin-account bdi").TextContent);
        Assert.Contains(UiText.StepDone, page.Find(".step-done").TextContent);

        page.Find(".signin-account button").Click();
        Assert.Empty(page.FindAll("#personal-code, .signin-account, .step-done"));
        Assert.NotNull(page.Find("#personal-mobile"));
        Assert.Single(Server.Posts);
    }

    /// <summary>The path in the head of a case says only what the case itself says.</summary>
    [Theory]
    [InlineData("Open", "NotConfirmed", 1, "بررسی اولیه")]
    // A confirmed case may be anywhere from the assessment on, so without more the head names no present stage.
    [InlineData("Open", "Ready", 2, null)]
    [InlineData("Open", "Ready", 3, "درخواست خسارت", 3)]
    [InlineData("Closed", "Ready", 5, null)]
    [InlineData("Draft", "NotConfirmed", 0, "ثبت حادثه")]
    [InlineData("Cancelled", "Ready", null, null)]
    [InlineData("Duplicate", "NotConfirmed", null, null)]
    public void TheHeadOfACase_ShowsHowFarItIs(string state, string readiness, int? done, string? present, int? stage = null)
    {
        CaseItem item = new(Guid.NewGuid(), state, DateTimeOffset.UnixEpoch, "TwoVehicle", "Financial", null, null, ReviewReadiness: readiness);

        IRenderedComponent<CaseHead> head = Render<CaseHead>(x => x.Add(p => p.Item, item).Add(p => p.Stage, stage));

        Assert.Equal(done is null ? 0 : 5, head.FindAll(".case-path .step").Count);
        Assert.Equal(done ?? 0, head.FindAll(".case-path .step-done").Count);
        Assert.Equal(present, head.FindAll(".case-path [aria-current=step] .step-name").SingleOrDefault()?.TextContent);
    }
}
