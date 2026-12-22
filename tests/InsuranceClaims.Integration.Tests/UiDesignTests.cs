using System.Net;
using System.Text.RegularExpressions;
using InsuranceClaims.Host.Branding;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The design tokens and the per-brokerage brands, as the host serves them. No database server is
/// needed.
/// </summary>
public sealed partial class UiDesignTests
{
    private static readonly Guid OrganizationA = Guid.NewGuid();
    private static readonly Guid OrganizationB = Guid.NewGuid();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static Dictionary<string, string> TwoBrands => new()
    {
        ["Branding:ProductName"] = "Synthetic platform",
        ["Branding:Brokerages:test-a:OrganizationId"] = OrganizationA.ToString(),
        ["Branding:Brokerages:test-a:ProductName"] = "Synthetic brand A",
        ["Branding:Brokerages:test-a:LogoPath"] = "/brands/test-a.svg",
        ["Branding:Brokerages:test-a:PrimaryColor"] = "#0B3D4A",
        ["Branding:Brokerages:test-a:AccentColor"] = "#5EEAD4",
        ["Branding:Brokerages:test-b:OrganizationId"] = OrganizationB.ToString(),
        ["Branding:Brokerages:test-b:ProductName"] = "Synthetic brand B",
        ["Branding:Brokerages:test-b:LogoPath"] = "/brands/test-b.svg",
        ["Branding:Brokerages:test-b:PrimaryColor"] = "#3B1F4E",
        ["Branding:Brokerages:test-b:AccentColor"] = "#FBBF24",
    };

    [Theory]
    [InlineData("/b/test-a/sign-in", "Synthetic brand A", "#0B3D4A", "Synthetic brand B")]
    [InlineData("/b/test-b/sign-in", "Synthetic brand B", "#3B1F4E", "Synthetic brand A")]
    public async Task EachBrokeragesAddress_CarriesItsOwnBrand_AndNotTheOther(
        string path, string name, string primary, string other)
    {
        await using ApiTestHost host = await HostAsync(TwoBrands);
        using HttpClient browser = host.Anonymous();

        string html = await browser.GetStringAsync(path, Cancel);

        Assert.Contains($"<body style=\"--brand-primary:{primary};", html);
        // The name travels to the browser inside the component's parameters.
        Assert.Contains(name, Parameters(html));
        Assert.DoesNotContain(other, Parameters(html));
    }

    [Theory]
    [InlineData("/sign-in")]
    [InlineData("/b/unknown/sign-in")]
    public async Task AnyOtherAddress_ShowsThePlatformBrand(string path)
    {
        await using ApiTestHost host = await HostAsync(TwoBrands);
        using HttpClient browser = host.Anonymous();

        string parameters = Parameters(await browser.GetStringAsync(path, Cancel));

        Assert.Contains("Synthetic platform", parameters);
        Assert.DoesNotContain("Synthetic brand", parameters);
    }

    [Theory]
    [InlineData("/sign-in", "class=\"skeleton-signin\"")]
    [InlineData("/b/test-a/sign-in", "class=\"skeleton-signin\"")]
    [InlineData("/cases", "class=\"skeleton-page\"")]
    public async Task WhileTheApplicationLoads_ThePageShowsTheShapeOfWhatIsComing(string path, string shape)
    {
        await using ApiTestHost host = await HostAsync(TwoBrands);
        using HttpClient browser = host.Anonymous();

        Assert.Contains(shape, await browser.GetStringAsync(path, Cancel));
    }

    /// <summary>After sign-in the organization of the session chooses, not the address.</summary>
/// <summary>After sign-in the organization of the session chooses, not the address.</summary>
[Fact]
public async Task TheOrganization_ChoosesTheBrand_AndAnUnconfiguredOneGetsThePlatforms()
{
    await using ApiTestHost host = await HostAsync(TwoBrands);
    await using var scope = host.Services.CreateAsyncScope();

    IOrganizationBrandSource brands =
        scope.ServiceProvider.GetRequiredService<IOrganizationBrandSource>();

    var brandA = await brands.ForAsync(OrganizationA, Cancel);
    var brandB = await brands.ForAsync(OrganizationB, Cancel);
    var unknownBrand = await brands.ForAsync(Guid.NewGuid(), Cancel);
    var platformBrand = await brands.ForAsync(null, Cancel);

    Assert.Equal("Synthetic brand A", brandA.ProductName);
    Assert.Equal("/brands/test-b.svg", brandB.LogoPath);
    Assert.Equal("test-b", brandB.Key);
    Assert.Equal("Synthetic platform", unknownBrand.ProductName);
    Assert.Equal("Synthetic platform", platformBrand.ProductName);
    Assert.IsType<BrandCatalog>(brands);
}

    [Theory]
    [InlineData("/brands/test-a.svg", "image/svg+xml")]
    [InlineData("/brands/test-b.svg", "image/svg+xml")]
    [InlineData("/fonts/Vazirmatn.woff2", "font/woff2")]
    [InlineData("/tokens.css", "text/css")]
    [InlineData("/sign-in.css", "text/css")]
    [InlineData("/shell.js", "text/javascript")]
    public async Task TheFilesOfTheDesign_AreServedByThisHost(string path, string type)
    {
        await using ApiTestHost host = await HostAsync();
        using HttpClient browser = host.Anonymous();

        using HttpResponseMessage response = await browser.GetAsync(path, Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(type, response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("app.css")]
    [InlineData("sign-in.css")]
    public void TheStyles_TakeEveryColourSizeAndTime_FromTheTokens(string file)
    {
        // Comments and media conditions are not declarations.
        string styles = MediaCondition().Replace(Comment().Replace(Asset(file), string.Empty), "@media");

        Assert.Empty(RawColour().Matches(styles).Select(x => x.Value));
        Assert.Empty(RawMeasure().Matches(styles).Select(x => x.Value));
    }

    [Theory]
    [InlineData("app.css")]
    [InlineData("tokens.css")]
    [InlineData("sign-in.css")]
    public void EveryTokenTheStylesUse_IsDefined(string file)
    {
        string tokens = Asset("tokens.css");
        string[] used = [.. TokenUse().Matches(Asset(file)).Select(x => x.Groups[1].Value).Distinct()];

        Assert.NotEmpty(used);
        Assert.All(used, x => Assert.Contains($"{x}:", tokens));
    }

    /// <summary>No font, script or style comes from another site.</summary>
    [Theory]
    [InlineData("app.css")]
    [InlineData("tokens.css")]
    [InlineData("sign-in.css")]
    [InlineData("shell.js")]
    public void TheDesignFiles_NameNoOtherSite(string file) =>
        Assert.DoesNotMatch(@"(?i)(?:https?:)?//[a-z0-9]", Comment().Replace(Asset(file), string.Empty));

    [Fact]
    public void SignIn_InheritsTheBundledFont_AndDeclaresNoSeparateAssets()
    {
        string styles = Comment().Replace(Asset("sign-in.css"), string.Empty);
        Assert.DoesNotMatch(@"(?i)@(?:import|font-face)\b|\burl\s*\(|\bfont(?:-family)?\s*:", styles);
        Assert.Contains("font-family: var(--font-family)", Asset("app.css"));
        Assert.Contains("""url("fonts/Vazirmatn.woff2")""", Asset("tokens.css"));
    }

    /// <summary>
    /// In Persian type the middle dot is drawn like the digit zero (۰): beside a count, date or amount
    /// «ثبت‌شده · ۴» reads as forty. The interface separates with «،», a colon or a dash instead.
    /// </summary>
    [Fact]
    public void TheInterface_NeverSeparatesWithAMiddleDot()
    {
        string client = Path.Combine(OpenApiContractTests.RepositoryRoot(), "src", "Web", "InsuranceClaims.Client");
        string[] generated = [$"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"];
        string[] offenders = [.. Directory.EnumerateFiles(client, "*", SearchOption.AllDirectories)
            .Where(x => x.EndsWith(".razor", StringComparison.Ordinal) || x.EndsWith(".cs", StringComparison.Ordinal))
            .Where(x => !generated.Any(x.Contains))
            .Where(x => File.ReadAllText(x).Contains('\u00B7'))
            .Select(x => Path.GetRelativePath(client, x))];

        Assert.NotEmpty(Directory.EnumerateFiles(client, "*.razor", SearchOption.AllDirectories));
        Assert.Empty(offenders);
    }

    private static string Asset(string name) => File.ReadAllText(Path.Combine(
        OpenApiContractTests.RepositoryRoot(), "src", "Web",
        name == "sign-in.css" ? "InsuranceClaims.Client" : "InsuranceClaims.Host", "wwwroot", name));

    /// <summary>The parameters of the page's components, which it carries encoded.</summary>
    private static string Parameters(string html) => string.Concat(Regex.Matches(html, "\"parameterValues\":\"([^\"]+)\"")
        .Select(x => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(x.Groups[1].Value))));

    private static Task<ApiTestHost> HostAsync(Dictionary<string, string>? configuration = null) =>
        ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            ServeUi = true,
            Configuration = configuration ?? [],
        });

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"@media[^{]*")]
    private static partial Regex MediaCondition();

    [GeneratedRegex(@"#[0-9a-fA-F]{3,8}\b(?![^{};]*\{)|\b(rgba?|hsla?)\(")]
    private static partial Regex RawColour();

    [GeneratedRegex(@"(?<![\w-])\d*\.?\d+(px|rem|em|ms|s)\b")]
    private static partial Regex RawMeasure();

    [GeneratedRegex(@"var\((--[a-z0-9-]+)")]
    private static partial Regex TokenUse();
}
