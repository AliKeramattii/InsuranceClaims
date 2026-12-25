using System.Net;
using System.Reflection;
using System.Text.Json;
using AngleSharp.Dom;
using Bunit;
using InsuranceClaims.Client.Auth;
using InsuranceClaims.Client.Branding;
using InsuranceClaims.Client.Resources;
using Xunit;

namespace InsuranceClaims.Client.Tests;

/// <summary>Per-brokerage branding, the states of the interface and what keyboard users rely on.</summary>
public sealed class BrandAndShellDesignTests : ClientTestContext
{
    /// <summary>The two synthetic brands, as in scripts/test-brands.json.</summary>
    public static TheoryData<string, string, string, string> TestBrands => new()
    {
        { "test-a", "Synthetic brand A", "#0B3D4A", "#5EEAD4" },
        { "test-b", "Synthetic brand B", "#3B1F4E", "#FBBF24" },
    };

    [Theory]
    [MemberData(nameof(TestBrands))]
    public void BeforeSignIn_TheBrandOfTheAddress_IsShown(string key, string name, string primary, string accent)
    {
        Navigation.NavigateTo($"/b/{key}/sign-in");

        IRenderedComponent<Routes> page = Render<Routes>(parameters => parameters
            .Add(x => x.ProductName, name)
            .Add(x => x.LogoPath, $"/brands/{key}.svg")
            .Add(x => x.PrimaryColor, primary)
            .Add(x => x.AccentColor, accent)
            .Add(x => x.BrandKey, key));

        page.WaitForElement("#credentials-form");
        Assert.Equal(name, page.Find(".brand-name").TextContent);
        Assert.Equal($"/brands/{key}.svg", page.Find(".brand-logo").GetAttribute("src"));
        Assert.Equal($"--brand-primary:{primary};--brand-accent:{accent};", page.Find(".signin").GetAttribute("style"));
    }

    [Theory]
    [MemberData(nameof(TestBrands))]
    public void AfterSignIn_TheBrandOfTheSession_IsShown_WhateverTheAddressWas(
        string key, string name, string primary, string accent)
    {
        Server.SignedIn = true;
        Server.SessionBrand = JsonSerializer.Serialize(
            new BrandInfo(key, name, $"/brands/{key}.svg", primary, accent), JsonSerializerOptions.Web);
        Navigation.NavigateTo("/cases");

        // The page was loaded under another brand's address.
        IRenderedComponent<Routes> page = Render<Routes>(parameters => parameters
            .Add(x => x.ProductName, "Synthetic other brand")
            .Add(x => x.PrimaryColor, "#003366"));

        page.WaitForElement("#sign-out");
        Assert.All(page.FindAll(".brand-name"), x => Assert.Equal(name, x.TextContent));
        Assert.Equal($"--brand-primary:{primary};--brand-accent:{accent};", page.Find(".shell").GetAttribute("style"));
        Assert.DoesNotContain("Synthetic other brand", page.Markup);
    }

    [Fact]
    public void SigningOut_ReturnsToTheBrokeragesOwnAddress()
    {
        Server.SignedIn = true;
        Server.SessionBrand = JsonSerializer.Serialize(
            new BrandInfo("test-a", "Synthetic brand A", null, null, null), JsonSerializerOptions.Web);
        Server.Answer("/api/auth/sign-out", HttpStatusCode.NoContent);
        Navigation.NavigateTo("/cases");

        // Seen as it happens: the test library does not really reload, so the history is written over.
        bool? fullLoad = null;
        Navigation.LocationChanged += (_, change) =>
        {
            if (change.Location.EndsWith("/b/test-a/sign-in", StringComparison.Ordinal))
            {
                fullLoad ??= Navigation.History.First().Options.ForceLoad;
            }
        };
        IRenderedComponent<Routes> page = Render<Routes>();
        page.WaitForElement("#sign-out");

        page.Find("#sign-out").Click();

        page.WaitForAssertion(() => Assert.True(fullLoad));
    }

    [Theory]
    // An accent that disappears into the primary colour gives way to the default one.
    [InlineData("#0B3D4A", "#14505F", "--brand-primary:#0B3D4A;")]
    // Where the default orange does not stand out either, white does.
    [InlineData("#9A3412", "#C2410C", "--brand-primary:#9A3412;--brand-accent:#FFFFFF;")]
    public void AnAccentThatCannotBeSeen_IsNotUsed(string primary, string accent, string expected) =>
        Assert.Equal(expected, BrandSettings.ColorVariables(primary, accent));

    [Theory]
    [InlineData("test-a", true)]
    [InlineData("a", true)]
    [InlineData("", false)]
    [InlineData("-a", false)]
    [InlineData("A", false)]
    [InlineData("a/b", false)]
    [InlineData("..", false)]
    [InlineData("a b", false)]
    public void ABrandKey_IsSafeInAnAddress(string key, bool accepted) =>
        Assert.Equal(accepted, BrandSettings.IsKey(key));

    [Theory]
    [InlineData("/b/test-a/sign-in")]
    [InlineData("/b/test-a/sign-in?returnUrl=%2F")]
    [InlineData("/B/test-a/Sign-In")]
    public void ABrokeragesSignInPage_IsNotAReturnAddress(string value) =>
        Assert.Equal("/", ReturnPath.Safe(value));

    [Theory]
    [InlineData("/cases/review?state=Open", "/insuranceclaims/cases/review?state=Open")]
    [InlineData("/../sign-in", "/insuranceclaims/")]
    [InlineData("/%2E%2e/api", "/insuranceclaims/")]
    [InlineData("//external.example/", "/insuranceclaims/")]
    public void ReturnAddressStaysInsideTheInstallation(string value, string expected) =>
        Assert.Equal(expected, new Uri(new Uri("https://localhost/insuranceclaims/"), ReturnPath.ForNavigation(value)).PathAndQuery);

    [Fact]
    public void AMissingField_IsMarked_AndTiedToItsMessage()
    {
        IRenderedComponent<Routes> page = OpenSignIn();
        page.Find("#login").Input("synthetic@example.invalid");

        page.Find("#credentials-form").Submit();

        Assert.Null(page.Find("#login").GetAttribute("aria-invalid"));
        IElement password = page.Find("#password");
        Assert.Equal("true", password.GetAttribute("aria-invalid"));
        Assert.Equal("password-error", password.GetAttribute("aria-describedby"));
        Assert.Equal(UiText.PasswordRequired, page.Find("#password-error").TextContent);
        Assert.Equal(UiText.CaptchaRequired, page.Find("#captcha-error").TextContent);
    }

    [Fact]
    public void ThePassword_CanBeShown_AndHiddenAgain()
    {
        IRenderedComponent<Routes> page = OpenSignIn();
        Assert.Equal("false", page.Find("#show-password").GetAttribute("aria-pressed"));

        page.Find("#show-password").Click();
        Assert.Equal("text", page.Find("#password").GetAttribute("type"));
        Assert.Equal("true", page.Find("#show-password").GetAttribute("aria-pressed"));

        page.Find("#show-password").Click();
        Assert.Equal("password", page.Find("#password").GetAttribute("type"));
    }

    [Fact]
    public void TheCurrentStep_IsMarked_WithPersianNumbers()
    {
        Server.Answer("/api/auth/staff/sign-in", HttpStatusCode.Accepted, """{"expiresAt":"2030-01-01T00:00:00Z"}""");
        IRenderedComponent<Routes> page = OpenSignIn();
        Assert.Equal(["۱", "۲"], page.FindAll(".step-number").Select(x => x.TextContent));
        Assert.Contains(UiText.StepPassword, page.Find(".step[aria-current=step]").TextContent);

        page.Find("#login").Input("synthetic@example.invalid");
        page.Find("#password").Input("Synthetic-component-password");
        page.Find("#captcha").Input("synthetic-captcha");
        page.Find("#credentials-form").Submit();

        page.WaitForElement("#code-form");
        Assert.Contains(UiText.StepCode, page.Find(".step[aria-current=step]").TextContent);
        // The finished step is said so, not only drawn differently.
        Assert.Contains(UiText.StepDone, page.Find(".step-done").TextContent);
    }

    [Fact]
    public void TheMenu_HasAnOpenerAndACloser_WithNames_AndEachLinkAnIcon()
    {
        Server.SignedIn = true;
        Server.Answer("/api/cases", System.Net.HttpStatusCode.OK, """{"items":[]}""");
        Navigation.NavigateTo("/cases");
        IRenderedComponent<Routes> page = Render<Routes>();
        page.WaitForElement("#sign-out");

        Assert.NotNull(page.Find("#nav-drawer").GetAttribute("popover"));
        Assert.Equal(UiText.OpenMenu, page.Find(".menu-button").GetAttribute("aria-label"));
        Assert.Equal("nav-drawer", page.Find(".menu-button").GetAttribute("popovertarget"));
        Assert.Equal(UiText.CloseMenu, page.Find(".drawer-close").GetAttribute("aria-label"));
        // Five places of work, then the organization and the account, which the drawer also has to reach.
        Assert.Equal(7, page.FindAll("nav a svg[aria-hidden=true]").Count);
        // The page that is open is said so, not only coloured.
        Assert.Equal("page", page.Find("nav a.active").GetAttribute("aria-current"));
        page.WaitForAssertion(() => Assert.Equal(UiText.CasesEmpty, page.Find(".state h2").TextContent));
    }

    [Fact]
    public void AnUnknownAddress_SaysSo_AndOffersTheWayHome()
    {
        Navigation.NavigateTo("/not-found");

        IRenderedComponent<Routes> page = Render<Routes>();

        page.WaitForElement(".page-state");
        Assert.Equal(UiText.NotFoundTitle, page.Find(".page-state h1").TextContent);
        Assert.Equal(UiText.BackHome, page.Find(".page-state a").TextContent);
    }

    [Fact]
    public void NumbersAreWrittenWithPersianDigits_AndOtherTextIsKept()
    {
        Assert.Equal("۱۲۳۴۵۶۷۸۹۰", PersianDigits.Of("1234567890"));
        Assert.Equal("۴۲", PersianDigits.Of(42));
        Assert.Equal("پرونده A-۷", PersianDigits.Of("پرونده A-7"));
    }

    [Fact]
    public void NoTextOfTheInterface_HasALatinDigit() =>
        Assert.All(
            typeof(UiText).GetProperties(BindingFlags.Public | BindingFlags.Static),
            x => Assert.DoesNotContain((string)x.GetValue(null)!, char.IsAsciiDigit));

    private IRenderedComponent<Routes> OpenSignIn()
    {
        Navigation.NavigateTo("/sign-in");
        IRenderedComponent<Routes> page = Render<Routes>();
        page.WaitForElement("#credentials-form");
        return page;
    }
}
