using System.Security.Cryptography;
using System.Text;
using InsuranceClaims.Host.Bootstrap;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The Dev providers, the refusals of the bootstrap command, the phone confirmation and the phone
/// encryption. No database server is needed.
/// </summary>
public sealed class BootstrapGateTests
{
    // Never opened.
    private const string Offline = "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Production", true, false)]
    [InlineData("Production", false, true)]
    [InlineData("Production", true, true)]
    [InlineData("Staging", true, false)]
    [InlineData("Staging", false, true)]
    [InlineData("Test", true, true)]
    public async Task DevProvider_OutsideDevelopment_StopsTheStartup(string environment, bool otp, bool captcha)
    {
        InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline)
            {
                Environment = environment,
                UseDevConsoleOtp = otp,
                UseDevTestCaptcha = captcha,
            }));

        Assert.Contains("only in the Development environment", failure.Message, StringComparison.Ordinal);
        Assert.Contains("UseDev", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>A registered real provider must not hide a Dev switch that was left on.</summary>
    [Fact]
    public async Task DevSwitchOutsideDevelopment_StopsTheStartup_EvenWhenOtherProvidersAreRegistered()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline)
            {
                WithProviders = true,
                UseDevTestCaptcha = true,
            }));
    }

    [Fact]
    public async Task InDevelopment_TheDevProvidersAreUsed_AndTheCodeGoesToTheConsoleNotTheLog()
    {
        await using BootstrapHost host = await BootstrapHost.StartAsync(Offline);
        IOtpDelivery delivery = host.Api.Services.GetRequiredService<IOtpDelivery>();
        ICaptchaVerifier captcha = host.Api.Services.GetRequiredService<ICaptchaVerifier>();

        await delivery.DeliverAsync(
            new OtpDeliveryRequest(Guid.NewGuid(), new byte[] { 1 }, "048213", DateTimeOffset.UtcNow), Cancel);

        Assert.IsType<DevConsoleOtpDelivery>(delivery);
        Assert.IsType<DevTestCaptchaVerifier>(captcha);
        Assert.Equal("048213", host.LatestCode);
        Assert.DoesNotContain("048213", host.Api.Logs.All, StringComparison.Ordinal);
        Assert.True(await captcha.VerifyAsync("dev-captcha-pass", Cancel));
        Assert.False(await captcha.VerifyAsync("anything-else", Cancel));
    }

    [Fact]
    public async Task Bootstrap_RefusesRedirectedInput_BeforeAskingAnything()
    {
        await using BootstrapHost host = await BootstrapHost.StartAsync(Offline);
        ScriptedOperator person = new("ModelOnly", () => "000000") { IsInteractive = false };

        BootstrapResult result = await host.RunAsync(person);

        Assert.Equal(BootstrapResult.Refused, result);
        Assert.Empty(person.Asked);
    }

    [Fact]
    public async Task Bootstrap_WithoutAWayToSendACode_IsRefused()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(Offline));
        ScriptedOperator person = new("ModelOnly", () => "000000");
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();

        BootstrapResult result = await scope.ServiceProvider.GetRequiredService<FirstAdminBootstrap>()
            .RunAsync(person, Cancel);

        Assert.Equal(BootstrapResult.Refused, result);
        Assert.Empty(person.Asked);
        Assert.Contains("OTP delivery provider", person.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bootstrap_WithTheWrongDatabaseName_StopsBeforeConnecting()
    {
        await using BootstrapHost host = await BootstrapHost.StartAsync(Offline);
        ScriptedOperator person = new("SomeOtherDatabase", () => "000000");

        BootstrapResult result = await host.RunAsync(person);

        Assert.Equal(BootstrapResult.Cancelled, result);
        Assert.Single(person.Asked);
    }

    [Theory]
    [InlineData("bootstrap-first-admin", "--password", "Synthetic-typed-secret")]
    [InlineData("bootstrap-first-admin", "Synthetic-typed-secret")]
    [InlineData("reset-staff-password", "--password", "Synthetic-typed-secret")]
    [InlineData("Synthetic-typed-secret")]
    public async Task Command_TakesNothingElseFromTheCommandLine_AndDoesNotRepeatIt(params string[] args)
    {
        ScriptedOperator person = new("ModelOnly", () => "000000");

        int exit = await OperatorCommands.RunAsync(args, person);

        Assert.Equal(2, exit);
        Assert.Empty(person.Asked);
        Assert.DoesNotContain("Synthetic-typed-secret", person.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PhoneCode_ThatIsRight_ConfirmsThePhone()
    {
        await using BootstrapHost host = await BootstrapHost.StartAsync(Offline);

        PendingEnrollment pending = await SendPhoneCodeAsync(host);

        Assert.True(pending.ConfirmPhone(host.LatestCode));
        Assert.True(pending.PhoneConfirmed);
    }

    [Fact]
    public async Task PhoneCode_IsDeadAfterFiveWrongOnes()
    {
        await using BootstrapHost host = await BootstrapHost.StartAsync(Offline);
        PendingEnrollment pending = await SendPhoneCodeAsync(host);
        string code = host.LatestCode;
        string wrong = code == "000000" ? "000001" : "000000";
        for (int attempt = 0; attempt < PendingEnrollment.MaxAttempts; attempt++)
        {
            Assert.False(pending.ConfirmPhone(wrong));
        }

        Assert.False(pending.ConfirmPhone(code));
        Assert.False(pending.PhoneConfirmed);
        Assert.False(pending.CanStillBeConfirmed);
    }

    [Fact]
    public async Task PhoneCode_ExpiresAfterFiveMinutes()
    {
        await using BootstrapHost host = await BootstrapHost.StartAsync(Offline);
        PendingEnrollment pending = await SendPhoneCodeAsync(host);

        host.Api.Clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        Assert.False(pending.ConfirmPhone(host.LatestCode));
    }

    [Theory]
    [InlineData("09000000001", "+989000000001")]
    [InlineData("0900 000-0001", "+989000000001")]
    [InlineData("۰۹۰۰۰۰۰۰۰۰۱", "+989000000001")]
    [InlineData("00989000000001", "+989000000001")]
    [InlineData("+989000000001", "+989000000001")]
    [InlineData("+1 (202) 555-0100", "+12025550100")]
    [InlineData("9000000001", null)]
    [InlineData("+0989000000001", null)]
    [InlineData("0900000000a", null)]
    [InlineData("+12345", null)]
    [InlineData("", null)]
    public void Phone_IsNormalizedOrRefused(string typed, string? expected)
    {
        Assert.Equal(expected, PhoneNumbers.Normalize(typed));
    }

    [Fact]
    public void Phone_IsEncrypted_BoundToItsRowAndKey_AndTamperingIsDetected()
    {
        const string Phone = "+989000000001";
        PhoneProtector protector = Protector(RandomNumberGenerator.GetBytes(32));
        Guid row = Guid.NewGuid();

        byte[] first = protector.Protect(row, Phone);
        byte[] second = protector.Protect(row, Phone);

        Assert.Equal(Phone, protector.Unprotect(row, first));
        Assert.NotEqual(first, second);
        Assert.DoesNotContain("9000000001", Encoding.Latin1.GetString(first), StringComparison.Ordinal);
        Assert.Equal(protector.LookupKey(Phone), protector.LookupKey(Phone));
        Assert.Equal(32, protector.LookupKey(Phone).Length);
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(Guid.NewGuid(), first));
        Assert.ThrowsAny<CryptographicException>(
            () => Protector(RandomNumberGenerator.GetBytes(32)).Unprotect(row, first));
        first[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(row, first));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64")]
    [InlineData("c2hvcnQ=")]
    public void PhoneKey_MissingOrTooShort_IsNotConfigured(string? key)
    {
        PhoneProtector protector = new(new ConfigurationBuilder()
            .AddInMemoryCollection([new(PhoneProtector.KeySetting, key)])
            .Build());

        Assert.False(protector.IsConfigured);
        Assert.Throws<InvalidOperationException>(() => protector.Protect(Guid.NewGuid(), "+989000000001"));
    }

    private static async Task<PendingEnrollment> SendPhoneCodeAsync(BootstrapHost host)
    {
        await using AsyncServiceScope scope = host.Api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IStaffEnrollment>()
            .SendPhoneCodeAsync("synthetic@example.invalid", "Synthetic-password-1", "+989000000001", Cancel);
    }

    private static PhoneProtector Protector(byte[] key) => new(new ConfigurationBuilder()
        .AddInMemoryCollection([new(PhoneProtector.KeySetting, Convert.ToBase64String(key))])
        .Build());
}
