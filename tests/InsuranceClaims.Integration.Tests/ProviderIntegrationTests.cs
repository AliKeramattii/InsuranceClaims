using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using InsuranceClaims.Host.Providers;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Ntf.Notifications;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class ProviderIntegrationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class Wire(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls;
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        public Gateway Gateway => new("test", new Uri("https://gateway.invalid"), "synthetic", this, NullLogger<Gateway>.Instance);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Assert.Equal("gateway.invalid", request.RequestUri!.Host);
            Assert.Empty(request.RequestUri.Query);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            return send(request);
        }
    }

    [Theory]
    [InlineData("http://gateway.invalid")]
    [InlineData("https://someone@gateway.invalid")]
    [InlineData("https://gateway.invalid/a")]
    [InlineData("https://gateway.invalid?secret")]
    [InlineData("https://localhost")]
    public void InvalidDestinationsNeverActivate(string origin) => Assert.Null(Gateway.Origin(origin));

    [Fact]
    public void ProviderFramesNeverShareAnOrigin()
    {
        var configuration = new ConfigurationManager
        {
            ["Providers:Captcha:Enabled"] = "true",
            ["Providers:Captcha:FrameOrigin"] = "https://widget.invalid",
            ["Neshan:FrameOrigin"] = "https://widget.invalid/",
        };
        var error = Assert.Throws<InvalidOperationException>(() => ProviderSetup.Add(new ServiceCollection(), configuration));
        Assert.Contains("distinct origins", error.Message);
    }

    [Fact]
    public void ConfigurationRequiresDistinctCredentialsAndEvidence()
    {
        var config = new ConfigurationManager();
        config["Providers:Otp:Enabled"] = "true";
        Assert.Throws<InvalidOperationException>(() => ProviderSetup.Add(new ServiceCollection(), config));
        foreach (string name in new[] { "Otp", "Sms" })
        {
            config[$"Providers:{name}:Enabled"] = "true";
            config[$"Providers:{name}:Origin"] = "https://gateway.invalid";
            config[$"Providers:{name}:Token"] = new string('t', 40);
            config[$"Providers:{name}:ApprovalId"] = Guid.NewGuid().ToString();
        }
        Assert.Throws<InvalidOperationException>(() => ProviderSetup.Add(new ServiceCollection(), config));
        config["Providers:Sms:Token"] = new string('s', 40);
        var services = new ServiceCollection();
        ProviderSetup.Add(services, config);
        using var provider = services.BuildServiceProvider();
        Assert.False(provider.GetRequiredService<IOptionalFeatureReadiness>().IsReady(PlatformFeatureActions.SmsNotifications));
    }

    [Fact]
    public async Task OtpIsBoundToItsPhoneAndExpiryAndCannotBeRetriedOnTimeout()
    {
        using var wire = new Wire(request =>
        {
            Assert.Equal("/v1/otp", request.RequestUri!.AbsolutePath);
            Assert.True(request.Headers.Contains("Idempotency-Key"));
            throw new TaskCanceledException();
        });
        var protector = new PhoneProtector(new ConfigurationManager
        {
            ["Identity:PhoneProtectionKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        });
        var delivery = new ProtectedDelivery(protector, new OtpTransport(wire.Gateway), TimeProvider.System);
        var id = Guid.NewGuid();
        var encrypted = protector.Protect(id, "+989000000000");
        var now = DateTimeOffset.UtcNow;
        await Assert.ThrowsAsync<InvalidOperationException>(() => delivery.DeliverAsync(new(id, encrypted, "test", now), Token));
        await Assert.ThrowsAnyAsync<CryptographicException>(() => delivery.DeliverAsync(new(Guid.NewGuid(), encrypted, "test", now.AddMinutes(1)), Token));
        Assert.Equal(0, wire.Calls);
        await Assert.ThrowsAsync<InvalidOperationException>(() => delivery.DeliverAsync(new(id, encrypted, "test", now.AddMinutes(1)), Token));
        Assert.Equal(1, wire.Calls);
    }

    [Fact]
    public async Task CaptchaRequiresConsumptionForExactHostActionAndLifetime()
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new("a.invalid");
        var issuedAt = DateTimeOffset.UtcNow;
        var status = "consumed";
        using var wire = new Wire(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { status, host = "a.invalid", action = "signin", issuedAt }),
        }));
        var captcha = new Captcha(wire.Gateway, new HttpContextAccessor { HttpContext = context }, TimeProvider.System);
        Assert.False(await captcha.VerifyAsync("dev-captcha-pass", "signin", Token));
        Assert.Equal(0, wire.Calls);
        Assert.True(await captcha.VerifyAsync("proof", "signin", Token));
        Assert.False(await captcha.VerifyAsync("proof", "fresh", Token));
        context.Request.Host = new("b.invalid");
        Assert.False(await captcha.VerifyAsync("proof", "signin", Token));
        context.Request.Host = new("a.invalid");
        status = "replayed";
        Assert.False(await captcha.VerifyAsync("proof", "signin", Token));
        status = "consumed";
        issuedAt = issuedAt.AddMinutes(-6);
        Assert.False(await captcha.VerifyAsync("proof", "signin", Token));
    }

    [Fact]
    public async Task StorageBindsCiphertextToExactObjectAndRejectsOverwrite()
    {
        byte[] bytes = "synthetic"u8.ToArray(), saved = [];
        using var wire = new Wire(async request =>
        {
            if (request.Method == HttpMethod.Get) return new(HttpStatusCode.OK) { Content = new ByteArrayContent(saved) };
            Assert.Contains(request.Headers.IfNoneMatch, h => h.Tag == "*");
            if (saved.Length > 0) return new(HttpStatusCode.PreconditionFailed);
            saved = await request.Content!.ReadAsByteArrayAsync(Token);
            return new(HttpStatusCode.Created);
        });
        var store = new PrivateFiles(wire.Gateway, new EphemeralDataProtectionProvider());
        var key = $"{Guid.NewGuid():N}/{Guid.NewGuid():N}";
        await Assert.ThrowsAsync<ArgumentException>(() => store.SaveAsync("../x", bytes, Token));
        await store.SaveAsync(key, bytes, Token);
        Assert.NotEqual(bytes, saved);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(key, bytes, Token));
        Assert.Equal(bytes, await store.ReadAsync(key, Token));
        await Assert.ThrowsAnyAsync<CryptographicException>(() => store.ReadAsync($"{Guid.NewGuid():N}/{key.Split('/')[1]}", Token));
    }

    [Theory]
    [InlineData("clean", true, FileScanVerdict.Clean)]
    [InlineData("clean", false, FileScanVerdict.Unknown)]
    [InlineData("infected", true, FileScanVerdict.Rejected)]
    [InlineData("unavailable", true, FileScanVerdict.Unknown)]
    [InlineData("timeout", true, FileScanVerdict.Unknown)]
    public async Task OnlyDigestBoundScanEvidenceCanRelease(string status, bool matches, FileScanVerdict expected)
    {
        byte[] bytes = "%PDF-synthetic"u8.ToArray();
        using var wire = new Wire(_ => status == "timeout" ? throw new TaskCanceledException()
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { status, evidence = Guid.NewGuid().ToString("N"),
                    sha256 = matches ? Convert.ToHexString(SHA256.HashData(bytes)) : "" }),
            }));
        var scanner = new PrivateScanner(wire.Gateway);
        Assert.Equal(expected, (await scanner.ScanAsync(bytes, "application/pdf", Token)).Verdict);
        Assert.Equal(1, wire.Calls);
    }

    [Fact]
    public async Task SmsOnlyUsesGenericOutboxNoticeAndStableId()
    {
        var id = Guid.NewGuid();
        using var wire = new Wire(request =>
        {
            Assert.Equal(id.ToString("N"), request.Headers.GetValues("Idempotency-Key").Single());
            Assert.Equal("/v1/notices", request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { status = "accepted" }) });
        });
        var sender = new BusinessSms(wire.Gateway);
        await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendAsync(new("09000000000", "private"), Token));
        var message = new SmsMessage("09000000000", SmsMessage.GenericNotice) { DeliveryId = id };
        await sender.SendAsync(message, Token);
        Assert.Equal("Accepted", message.Receipt);
        Assert.Equal(1, wire.Calls);
        Assert.Null(SmsDispatch.Source("Case.Registered"));
        Assert.Null(SmsDispatch.Source("DocumentResponse.Reviewed"));
        Assert.Equal("Case", SmsDispatch.Source("Case.Closed"));
        Assert.Equal("ClaimRequest", SmsDispatch.Source("ExternalPaymentRecorded"));
        Assert.Equal("DocumentRequest", SmsDispatch.Source("DocumentRequest.Created"));
    }
}
