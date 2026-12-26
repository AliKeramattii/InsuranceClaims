using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The built-in CAPTCHA (ADR-261), alone and behind the real API. No database server is needed.</summary>
public sealed partial class SumCaptchaTests
{
    internal const string CaptchaPath = "/api/auth/staff/captcha";
    private const string SignInPath = "/api/auth/staff/sign-in";

    private readonly TestClock clock = new();
    private readonly SumCaptcha captcha;

    public SumCaptchaTests() => captcha = new SumCaptcha(clock);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [GeneratedRegex("^حاصل جمع ([۱-۹]) و ([۱-۹]) چند است؟$")]
    private static partial Regex Question();

    /// <summary>What a person does: reads the two numbers and adds them.</summary>
    private static int Sum(string question)
    {
        Match match = Question().Match(question);
        Assert.True(match.Success, question);
        return match.Groups[1].Value[0] - '۰' + (match.Groups[2].Value[0] - '۰');
    }

    /// <summary>Asks the host for a question and answers it, ready to be sent as captchaResponse.</summary>
    internal static async Task<string> SolveAsync(HttpClient client, string action = "signin", int offBy = 0)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(CaptchaPath, new { action }, Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        return $"{body.GetProperty("challengeId").GetString()}.{Sum(body.GetProperty("question").GetString()!) + offBy}";
    }

    /// <summary>The product's own verifier in a host that otherwise has stand-ins.</summary>
    internal static void UseBuiltIn(IServiceCollection services) =>
        services.AddSingleton<ICaptchaVerifier>(provider => new SumCaptcha(provider.GetRequiredService<TimeProvider>()));

    private static string Written(int number, char zero) =>
        string.Concat(number.ToString(System.Globalization.CultureInfo.InvariantCulture).Select(x => (char)(zero + (x - '0'))));

    [Theory]
    [InlineData('0')]
    [InlineData('۰')]
    [InlineData('٠')]
    public async Task TheRightSum_PassesOnce_InAnyDigits(char zero)
    {
        // Enough questions to meet sums of one and of two digits.
        for (int round = 0; round < 50; round++)
        {
            CaptchaQuestion asked = captcha.Issue("signin");
            string response = $"{asked.ChallengeId}. {Written(Sum(asked.Question), zero)} ";

            Assert.True(await captcha.VerifyAsync(response, "signin", Cancel));
            Assert.False(await captcha.VerifyAsync(response, "signin", Cancel));
        }
    }

    [Fact]
    public async Task AWrongAnswer_UsesTheQuestionUp()
    {
        CaptchaQuestion asked = captcha.Issue("signin");
        int sum = Sum(asked.Question);

        Assert.False(await captcha.VerifyAsync($"{asked.ChallengeId}.{sum + 1}", "signin", Cancel));
        Assert.False(await captcha.VerifyAsync($"{asked.ChallengeId}.{sum}", "signin", Cancel));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("abc")]
    [InlineData("-7")]
    [InlineData("1e1")]
    [InlineData("0000000000000000007")]
    [InlineData("99999999999999999999")]
    public async Task WhatIsNoNumber_IsRefused(string typed) =>
        Assert.False(await captcha.VerifyAsync($"{captcha.Issue("signin").ChallengeId}.{typed}", "signin", Cancel));

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("7")]
    [InlineData("dev-captcha-pass")]
    [InlineData("unknown.7")]
    public async Task WhatNamesNoOpenQuestion_IsRefused(string response) =>
        Assert.False(await captcha.VerifyAsync(response, "signin", Cancel));

    [Fact]
    public async Task AQuestion_IsGoodOnlyForItsOwnAction_AndOnlyWithAnAction()
    {
        CaptchaQuestion other = captcha.Issue("fresh");
        CaptchaQuestion unnamed = captcha.Issue("fresh");

        Assert.False(await captcha.VerifyAsync($"{other.ChallengeId}.{Sum(other.Question)}", "signin", Cancel));
        Assert.False(await captcha.VerifyAsync($"{unnamed.ChallengeId}.{Sum(unnamed.Question)}", Cancel));
        CaptchaQuestion own = captcha.Issue("fresh");
        Assert.True(await captcha.VerifyAsync($"{own.ChallengeId}.{Sum(own.Question)}", "fresh", Cancel));
    }

    [Theory]
    [InlineData(4.9, true)]
    [InlineData(5.1, false)]
    public async Task AQuestion_ExpiresAfterFiveMinutes(double minutes, bool accepted)
    {
        CaptchaQuestion asked = captcha.Issue("signin");
        clock.Advance(TimeSpan.FromMinutes(minutes));

        Assert.Equal(accepted, await captcha.VerifyAsync($"{asked.ChallengeId}.{Sum(asked.Question)}", "signin", Cancel));
    }

    [Fact]
    public async Task ParallelUses_OfOneAnswer_SucceedOnce()
    {
        for (int round = 0; round < 50; round++)
        {
            CaptchaQuestion asked = captcha.Issue("signin");
            string response = $"{asked.ChallengeId}.{Sum(asked.Question)}";

            bool[] results = await Task.WhenAll(Enumerable.Range(0, 8)
                .Select(_ => Task.Run(() => captcha.VerifyAsync(response, "signin", Cancel), Cancel)));

            Assert.Single(results, passed => passed);
        }
    }

    [Fact]
    public async Task AFlood_GivesUpTheOldestQuestions_NotTheNewest()
    {
        CaptchaQuestion oldest = captcha.Issue("signin");
        CaptchaQuestion newest = oldest;
        for (int index = 0; index < SumCaptcha.Capacity; index++)
        {
            newest = captcha.Issue("signin");
        }

        Assert.False(await captcha.VerifyAsync($"{oldest.ChallengeId}.{Sum(oldest.Question)}", "signin", Cancel));
        Assert.True(await captcha.VerifyAsync($"{newest.ChallengeId}.{Sum(newest.Question)}", "signin", Cancel));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Development")]
    public async Task ItIsTheDefaultEverywhere_WithoutAnySetting(string environment)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            Environment = environment,
        });

        Assert.IsType<SumCaptcha>(host.Services.GetRequiredService<ICaptchaVerifier>());
    }

    [Fact]
    public async Task TheAnswerToTheBrowser_HoldsTheQuestion_AndNothingToFindTheSumWith()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);

        using HttpResponseMessage response = await client.PostAsJsonAsync(CaptchaPath, new { action = "signin" }, Cancel);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        Assert.Equal(["challengeId", "expiresAt", "question"],
            body.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.Equal(22, body.GetProperty("challengeId").GetString()!.Length);
        int sum = Sum(body.GetProperty("question").GetString()!);
        Assert.InRange(sum, 2, 18);
        Assert.DoesNotContain(body.GetProperty("challengeId").GetString()!, host.Logs.All, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SIGNIN")]
    [InlineData("other")]
    public async Task AnUnknownAction_Is400(string? action)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);

        using HttpResponseMessage response = await client.PostAsJsonAsync(CaptchaPath, new { action }, Cancel);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_request");
    }

    [Fact]
    public async Task AskingWithoutACsrfToken_Is400()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient client = host.Anonymous();

        using HttpResponseMessage response = await client.PostAsJsonAsync(CaptchaPath, new { action = "signin" }, Cancel);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "antiforgery_rejected");
    }

    [Fact]
    public async Task WhereAnotherVerifierIsInUse_NoQuestionIsMade_AndNothingIsCounted()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            Environment = Environments.Development,
            UseDevTestCaptcha = true,
        });
        Assert.IsType<DevTestCaptchaVerifier>(host.Services.GetRequiredService<ICaptchaVerifier>());
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);

        for (int attempt = 0; attempt <= AuthenticationPolicy.CaptchasPerMinutePerAddress; attempt++)
        {
            using HttpResponseMessage response = await client.PostAsJsonAsync(CaptchaPath, new { action = "signin" }, Cancel);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
    }

    [Fact]
    public async Task Questions_HaveTheirOwnLimit_AndLeaveTheSignInLimitAsItWas()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);
        for (int attempt = 0; attempt < AuthenticationPolicy.CaptchasPerMinutePerAddress; attempt++)
        {
            await SolveAsync(client);
        }

        using HttpResponseMessage limited = await client.PostAsJsonAsync(CaptchaPath, new { action = "signin" }, Cancel);
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");

        object credentials = new { loginIdentifier = "synthetic", password = "synthetic-password", captchaResponse = "x.1" };
        for (int attempt = 0; attempt < AuthenticationPolicy.RequestsPerMinutePerAddress; attempt++)
        {
            using HttpResponseMessage allowed = await client.PostAsJsonAsync(SignInPath, credentials, Cancel);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        using HttpResponseMessage blocked = await client.PostAsJsonAsync(SignInPath, credentials, Cancel);
        await AssertProblemAsync(blocked, HttpStatusCode.TooManyRequests, "rate_limited");

        using HttpClient neighbour = host.AnonymousFromLoopback(IPAddress.Parse("127.0.0.2"));
        await ApiTestHost.AddCsrfTokenAsync(neighbour);
        await SolveAsync(neighbour);
    }
}
