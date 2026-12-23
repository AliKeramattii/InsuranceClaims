using System.Net;
using System.Reflection;
using Bunit;
using InsuranceClaims.Client.Auth;
using InsuranceClaims.Client.Branding;
using InsuranceClaims.Client.Pages;
using InsuranceClaims.Client.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Client.Tests;

/// <summary>Route guard, sign-out, brand and texts of the shell.</summary>
public sealed class ShellTests : ClientTestContext
{
    [Theory]
    [InlineData("/", "%2F")]
    [InlineData("/cases", "%2Fcases")]
    [InlineData("/reports", "%2Freports")]
    [InlineData("/settings", "%2Fsettings")]
    public void WithoutASession_AProtectedPage_LeadsToSignIn(string address, string returnUrl)
    {
        Navigation.NavigateTo(address);

        IRenderedComponent<Routes> page = Render<Routes>();

        page.WaitForAssertion(() => Assert.Equal($"/sign-in?returnUrl={returnUrl}", Path));
        page.WaitForElement("#credentials-form");
        Assert.Empty(page.FindAll("nav"));
        Assert.Empty(page.FindAll("#sign-out"));
    }

    [Fact]
    public void WhenTheServerCannotConfirmASession_TheUserIsTreatedAsSignedOut()
    {
        Server.Unreachable = true;
        Navigation.NavigateTo("/cases");

        IRenderedComponent<Routes> page = Render<Routes>();

        page.WaitForElement("#credentials-form");
        Assert.Empty(page.FindAll("nav"));
    }

    /// <summary>A page added later is protected unless someone adds it here on purpose.</summary>
    [Fact]
    public void EveryPage_NeedsASession_ExceptTheListedOnes()
    {
        Type[] pages = [.. typeof(ClientAssemblyMarker).Assembly.GetTypes()
            .Where(x => x.GetCustomAttributes<RouteAttribute>().Any())];

        string[] open = [.. pages
            .Where(x => x.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
            .Select(x => x.Name)
            .Order(StringComparer.Ordinal)];

        Assert.Equal([nameof(NotFound), nameof(RuntimeCheck), nameof(SignIn)], open);
        Assert.All(pages, x => Assert.NotNull(x.GetCustomAttribute<AuthorizeAttribute>()));
    }

    [Fact]
    public void ASignedInUser_SeesThePage_TheMenu_AndTheOrganization()
    {
        Server.SignedIn = true;
        Server.Answer("/api/cases/summary", HttpStatusCode.OK, """{"total":0,"byState":[]}""");
        Navigation.NavigateTo("/reports");

        IRenderedComponent<Routes> page = Render<Routes>();

        page.WaitForElement("#sign-out");
        Assert.Equal(UiText.NavReports, page.Find("h1").TextContent);
        Assert.Equal(7, page.FindAll("nav a").Count);
        Assert.Equal(["administration", "account"], page.FindAll(".nav-secondary a").Select(x => x.GetAttribute("href")));
        Assert.NotNull(page.Find("nav a[href=notifications]"));
        Assert.Equal("اعضای کارگزاری", page.Find("nav a[href=members]").TextContent.Trim());
        Assert.Contains("Synthetic brokerage", page.Markup);
        // With no cases the page says so; it shows no sample numbers.
        page.WaitForAssertion(() => Assert.Contains(UiText.SummaryEmpty, page.Markup));
    }

    [Fact]
    public void WorkspaceMenuRequiresTheCorrespondingApiPermission()
    {
        Server.SignedIn = true;
        Server.CanReadMemberNav = false;
        Server.Answer("/api/cases/summary", HttpStatusCode.OK, """{"total":0,"byState":[]}""");
        Navigation.NavigateTo("/reports");

        IRenderedComponent<Routes> page = Render<Routes>();

        page.WaitForElement("nav a[href=cases]");
        Assert.Empty(page.FindAll("nav a[href=members]"));
    }

    [Fact]
    public void UnreadNoticesAreCountedInTheBellAndTheMenu_AndSaidInWords()
    {
        Server.SignedIn = true;
        Server.Answer("/api/notifications/unread-count", HttpStatusCode.OK, """{"unreadCount":120}""");
        Server.Answer("/api/cases/summary", HttpStatusCode.OK, """{"total":0,"byState":[]}""");
        Navigation.NavigateTo("/reports");

        IRenderedComponent<Routes> page = Render<Routes>();

        Assert.Equal("اعلان‌ها، ۱۲۰ خوانده‌نشده", page.WaitForElement(".topbar-inbox").GetAttribute("aria-label"));
        Assert.Equal("۹۹+", page.Find(".topbar-inbox .count").TextContent);
        Assert.Contains("۱۲۰ خوانده‌نشده", page.Find("nav a[href=notifications]").TextContent);
    }

    [Fact]
    public void TheMenuStaysWhileTheSameSessionIsCheckedAgain()
    {
        Server.SignedIn = true;
        Server.Answer("/api/cases/summary", HttpStatusCode.OK, """{"total":0,"byState":[]}""");
        Navigation.NavigateTo("/reports");
        IRenderedComponent<Routes> page = Render<Routes>();
        page.WaitForElement("nav a[href=members]");
        int missing = 0;
        page.OnMarkupUpdated += (_, _) => missing += page.FindAll("nav a[href=members]").Count == 0 ? 1 : 0;

        page.InvokeAsync(() => Navigation.NavigateTo("/settings"));

        page.WaitForAssertion(() => Assert.EndsWith("/settings", Path));
        Assert.Equal(0, missing);
    }

    [Fact]
    public async Task FreshActionUsesTheQuotedVersionAndItsOwnCsrfToken()
    {
        const string expiresAt = "2030-01-01T00:00:00Z";
        Server.Answer("/api/auth/fresh-action", HttpStatusCode.Accepted, $$"""{"expiresAt":"{{expiresAt}}"}""");
        Guid caseId = Guid.Parse("11111111-2222-4333-8444-555555555555");

        var result = await Services.GetRequiredService<AuthApi>()
            .StartFreshActionAsync(new("Case.Close", "\"v1\"", "synthetic") { CaseId = caseId }, Xunit.TestContext.Current.CancellationToken);

        Assert.Null(result.Error);
        Assert.Equal(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero), result.ExpiresAt);
        Sent command = Assert.Single(Server.Posts);
        Assert.Equal("synthetic-csrf", command.CsrfToken);
        using var body = System.Text.Json.JsonDocument.Parse(command.Body);
        Assert.Equal("Case.Close", body.RootElement.GetProperty("operation").GetString());
        Assert.Equal("\"v1\"", body.RootElement.GetProperty("version").GetString());
        Assert.Equal(caseId, body.RootElement.GetProperty("caseId").GetGuid());
        Assert.False(body.RootElement.TryGetProperty("paymentId", out _));
    }

    [Fact]
    public void ASignedInUser_OpeningSignIn_IsSentHome()
    {
        Server.SignedIn = true;
        Navigation.NavigateTo("/sign-in");

        IRenderedComponent<Routes> page = Render<Routes>();

        page.WaitForAssertion(() => Assert.Equal("/", Path));
    }

    [Fact]
    public void SignOut_SendsTheToken_AndReloadsTheSignInPage()
    {
        Server.SignedIn = true;
        Server.Answer("/api/auth/sign-out", HttpStatusCode.NoContent);
        Navigation.NavigateTo("/cases");

        // Seen as it happens: the test library does not really reload, so the history is written over.
        bool? fullLoad = null;
        Navigation.LocationChanged += (_, change) =>
        {
            if (change.Location.EndsWith("/sign-in", StringComparison.Ordinal))
            {
                fullLoad ??= Navigation.History.First().Options.ForceLoad;
            }
        };
        IRenderedComponent<Routes> page = Render<Routes>();
        page.WaitForElement("#sign-out");

        page.Find("#sign-out").Click();

        // A full load: in the browser this starts the application again, with nothing kept in memory.
        page.WaitForAssertion(() => Assert.True(fullLoad));
        Assert.Equal("synthetic-csrf", Assert.Single(Server.Posts).CsrfToken);
    }

    [Fact]
    public void AFailedSignOut_DoesNotPretendToHaveSignedOut()
    {
        Server.SignedIn = true;
        Server.Answer("/api/auth/sign-out", HttpStatusCode.BadRequest, ScriptedServer.Problem(400, "antiforgery_rejected"));
        Navigation.NavigateTo("/cases");
        IRenderedComponent<Routes> page = Render<Routes>();
        page.WaitForElement("#sign-out");

        page.Find("#sign-out").Click();

        page.WaitForElement("[role=alert]");
        Assert.Contains(UiText.ForProblem("antiforgery_rejected"), page.Find("[role=alert]").TextContent);
        Assert.Equal("/cases", Path);
    }

    [Fact]
    public void ASessionThatEnded_IsNoticedAtTheNextPage()
    {
        Server.SignedIn = true;
        Navigation.NavigateTo("/cases");
        IRenderedComponent<Routes> page = Render<Routes>();
        page.WaitForElement("#sign-out");

        Server.SignedIn = false;
        page.InvokeAsync(() => Navigation.NavigateTo("/reports"));

        page.WaitForElement("#credentials-form");
    }

    [Fact]
    public void AConfiguredBrand_ReplacesThePlaceholder()
    {
        Navigation.NavigateTo("/sign-in");

        IRenderedComponent<Routes> page = Render<Routes>(parameters => parameters
            .Add(x => x.ProductName, "Synthetic brand")
            .Add(x => x.LogoPath, "/brand/logo.svg"));

        page.WaitForElement(".brand-logo");
        Assert.Equal("/brand/logo.svg", page.Find(".brand-logo").GetAttribute("src"));
        Assert.Equal("Synthetic brand", page.Find(".brand-name").TextContent);
        Assert.DoesNotContain(UiText.BrandPlaceholder, page.Markup);
    }

    [Theory]
    [InlineData("https://elsewhere.invalid/logo.png")]
    [InlineData("//elsewhere.invalid/logo.png")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:image/png;base64,AAAA")]
    [InlineData("/brand/../../secret.png")]
    [InlineData("/brand/logo.html")]
    public void ALogoThatIsNotAnImageOfThisSite_IsIgnored(string path) =>
        Assert.Null(BrandSettings.From("Synthetic", path).LogoPath);

    [Theory]
    [InlineData("#222831", null, "--brand-primary:#222831;")]
    [InlineData("#003366", "#F97316", "--brand-primary:#003366;--brand-accent:#F97316;")]
    // White text on it would not be readable.
    [InlineData("#FDBA74", null, null)]
    [InlineData("red;} body{display:none", "url(x)", null)]
    [InlineData("#222831\n", null, null)]
    [InlineData("", "", null)]
    public void OnlySafeAndReadableColours_AreApplied(string? primary, string? accent, string? expected) =>
        Assert.Equal(expected, BrandSettings.ColorVariables(primary, accent));

    [Theory]
    [InlineData("/cases", "/cases")]
    [InlineData("/cases?page=2", "/cases?page=2")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("cases", "/")]
    [InlineData("https://elsewhere.invalid", "/")]
    [InlineData("//elsewhere.invalid", "/")]
    [InlineData("/\\elsewhere.invalid", "/")]
    [InlineData("/\t/elsewhere.invalid", "/")]
    [InlineData("/sign-in?returnUrl=%2F", "/")]
    public void OnlyALocalPath_IsAReturnAddress(string? value, string expected) =>
        Assert.Equal(expected, ReturnPath.Safe(value));

    [Fact]
    public void EveryTextProperty_HasAPersianText()
    {
        PropertyInfo[] texts = typeof(UiText).GetProperties(BindingFlags.Public | BindingFlags.Static);

        Assert.NotEmpty(texts);
        Assert.All(texts, x => Assert.False(string.IsNullOrWhiteSpace((string?)x.GetValue(null)), x.Name));
    }
}
