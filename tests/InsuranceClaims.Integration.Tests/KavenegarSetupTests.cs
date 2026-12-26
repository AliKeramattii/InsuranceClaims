using System.Net;
using System.Net.Http.Json;
using InsuranceClaims.Host.Providers;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The settings and the plug-in point for the Kavenegar senders, which are not written yet. Nothing is sent.</summary>
public sealed class KavenegarSetupTests
{
    private const string Offline = "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True";
    private const string SyntheticKey = "SYNTHETICKEY0123456789";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private sealed class FakeOtp : IOtpTransport
    {
        public string? Destination;

        public Task SubmitAsync(string destination, string code, DateTimeOffset expires, CancellationToken token)
        {
            Destination = destination;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeNotices : ISmsGateway
    {
        public bool IsConfigured => true;

        public Task SendAsync(SmsMessage message, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class PassedCaptcha : ICaptchaVerifier
    {
        public bool IsConfigured => true;

        public Task<bool> VerifyAsync(string response, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private static void Codes(IServiceCollection services, KavenegarOptions options) =>
        services.AddSingleton<IOtpTransport, FakeOtp>();

    private static void CodesAndNotices(IServiceCollection services, KavenegarOptions options)
    {
        Codes(services, options);
        services.AddSingleton<ISmsGateway, FakeNotices>();
    }

    /// <summary>The settings file of the product, with changes a deployment would make.</summary>
    private static ConfigurationManager Shipped(params (string Key, string Value)[] changes)
    {
        var configuration = new ConfigurationManager();
        configuration.AddJsonFile(Path.Combine(
            OpenApiContractTests.RepositoryRoot(), "src", "Web", "InsuranceClaims.Host", "appsettings.json"));
        foreach ((string key, string value) in changes) configuration[key] = value;
        return configuration;
    }

    private static ConfigurationManager Complete(params (string Key, string Value)[] changes) => Shipped(
    [
        ("Providers:Kavenegar:Enabled", "true"),
        ("Providers:Kavenegar:ApiKey", SyntheticKey),
        ("Providers:Kavenegar:OtpTemplate", "synthetic-template"),
        ("Providers:Kavenegar:SenderLine", "10000000"),
        .. changes,
    ]);

    private static string Refusal(IConfiguration configuration, Action<IServiceCollection, KavenegarOptions>? register)
    {
        string message = Assert.Throws<InvalidOperationException>(
            () => ProviderSetup.Add(new ServiceCollection(), configuration, register)).Message;
        Assert.DoesNotContain(SyntheticKey, message, StringComparison.Ordinal);
        return message;
    }

    [Fact]
    public void ShippedSettingsHoldOnlyEmptyPlaceholders()
    {
        Dictionary<string, string?> values = Shipped().GetSection(KavenegarOptions.Section).GetChildren()
            .ToDictionary(x => x.Key, x => x.Value);

        Assert.Equal(["ApiKey", "Enabled", "OtpTemplate", "SenderLine", "TimeoutSeconds"], values.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("False", values["Enabled"], ignoreCase: true);
        Assert.All(values.Where(x => x.Key != "Enabled"), x => Assert.Equal("", x.Value));
    }

    [Fact]
    public async Task InProduction_WithTheShippedSettings_NoCodeIsMadeUpAndSignInIsRefused()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline)
        {
            ConfigureServices = services =>
            {
                ProviderSetup.Add(services, Shipped());
                services.AddSingleton<ICaptchaVerifier>(new PassedCaptcha());
            },
        });
        Assert.IsType<UnconfiguredOtpDelivery>(host.Services.GetRequiredService<IOtpDelivery>());
        Assert.False(host.Services.GetRequiredService<ISmsGateway>().IsConfigured);
        using HttpClient client = host.Anonymous();
        await ApiTestHost.AddCsrfTokenAsync(client);

        using HttpResponseMessage response = await client.PostAsJsonAsync("/api/auth/staff/sign-in",
            new { loginIdentifier = "synthetic", password = "synthetic-password", captchaResponse = "synthetic" }, Cancel);

        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "authentication_unavailable");
    }

    /// <summary>
    /// Remove this test together with the first registration in KavenegarSenders.Register: it proves
    /// that enabling Kavenegar before the senders exist stops the application.
    /// </summary>
    [Fact]
    public void EnabledBeforeTheSendersExist_StopsTheStartup() =>
        Assert.Contains("KavenegarSenders.Register", Refusal(Complete(), register: null), StringComparison.Ordinal);

    [Theory]
    [InlineData("ApiKey", "")]
    [InlineData("ApiKey", "with space")]
    [InlineData("ApiKey", "with/slash")]
    [InlineData("OtpTemplate", " ")]
    [InlineData("SenderLine", "")]
    [InlineData("TimeoutSeconds", "0")]
    [InlineData("TimeoutSeconds", "31")]
    public void EnabledButIncomplete_StopsTheStartup(string key, string value) =>
        Assert.Contains(key, Refusal(Complete(("Providers:Kavenegar:" + key, value)), CodesAndNotices), StringComparison.Ordinal);

    [Fact]
    public void TwoSendersOfTheSameKind_StopTheStartup()
    {
        (string, string)[] Gateway(string name) =>
        [
            ($"Providers:{name}:Enabled", "true"),
            ($"Providers:{name}:Origin", "https://gateway.invalid"),
            ($"Providers:{name}:Token", new string('t', 40)),
            ($"Providers:{name}:ApprovalId", Guid.NewGuid().ToString()),
        ];

        Assert.Contains("Providers:Otp", Refusal(Complete(Gateway("Otp")), Codes), StringComparison.Ordinal);
        Assert.Contains("ISmsGateway", Refusal(Complete(Gateway("Sms")), CodesAndNotices), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public async Task RegisteredSenders_AreUsedForCodesAndNotices(string dispatch, bool ready)
    {
        var services = new ServiceCollection();
        ProviderSetup.Add(services, Complete(("Outbox:DispatchEnabled", dispatch)), CodesAndNotices);
        await using ServiceProvider provider = services.BuildServiceProvider();
        var protector = new PhoneProtector(new ConfigurationManager
        {
            ["Identity:PhoneProtectionKey"] = Convert.ToBase64String(new byte[32]),
        });
        var transport = Assert.IsType<FakeOtp>(provider.GetRequiredService<IOtpTransport>());
        var phone = Guid.NewGuid();

        await new ProtectedDelivery(protector, transport, TimeProvider.System).DeliverAsync(
            new(phone, protector.Protect(phone, "+989000000000"), "000000", DateTimeOffset.UtcNow.AddMinutes(1)), Cancel);

        Assert.Equal("+989000000000", transport.Destination);
        Assert.IsType<FakeNotices>(provider.GetRequiredService<ISmsGateway>());
        Assert.Equal(ready, provider.GetRequiredService<IOptionalFeatureReadiness>().IsReady(PlatformFeatureActions.SmsNotifications));
        KavenegarOptions options = provider.GetRequiredService<IOptions<KavenegarOptions>>().Value;
        Assert.Equal(SyntheticKey, options.ApiKey);
        Assert.Equal(TimeSpan.FromSeconds(KavenegarOptions.DefaultTimeoutSeconds), options.Timeout);
        Assert.DoesNotContain(SyntheticKey, options.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void CodesAlone_NeedNoSenderLineAndLeaveNoticesOff()
    {
        var services = new ServiceCollection();
        ProviderSetup.Add(services,
            Complete(("Providers:Kavenegar:SenderLine", ""), ("Outbox:DispatchEnabled", "true")), Codes);
        using ServiceProvider provider = services.BuildServiceProvider();

        Assert.False(provider.GetRequiredService<IOptionalFeatureReadiness>().IsReady(PlatformFeatureActions.SmsNotifications));
    }
}
