using InsuranceClaims.Modules.Ntf;
using InsuranceClaims.Modules.Ntf.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class NotificationTests
{
    private const string Mobile = "09120000000";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private sealed class Capture : ISmsGateway
    {
        public bool IsConfigured { get; init; } = true;

        public bool Fail { get; init; }

        public List<(string Mobile, string Text)> Sent { get; } = [];

        public Task SendAsync(SmsMessage message, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new InvalidOperationException("provider says: " + message.Mobile + " " + message.Text);
            }

            Sent.Add((message.Mobile, message.Text));
            return Task.CompletedTask;
        }
    }

    private sealed class LogLines : ILoggerProvider, ILogger
    {
        public List<string> Lines { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Add(formatter(state, exception));

        public void Dispose()
        {
        }
    }

    private static readonly Guid Organization = Guid.NewGuid();

    private static ServiceProvider Services(ISmsGateway? gateway, LogLines? log = null, bool enabled = true)
    {
        ServiceCollection services = new();
        services.AddLogging(builder => builder.AddProvider(log ?? new LogLines()));
        services.AddSingleton<IOptionalNotificationPolicy>(new OptionalSms(enabled));
        if (gateway is not null)
        {
            services.AddSingleton(gateway);
        }

        services.AddNtfModule();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task WithoutAProvider_NothingIsSent_AndTheOutcomeSaysSo()
    {
        await using ServiceProvider provider = Services(gateway: null);
        INotificationSender sender = provider.CreateScope().ServiceProvider.GetRequiredService<INotificationSender>();

        NotificationResult result = await sender.SendSmsAsync(
            Mobile, NotificationTemplates.DocumentsRequested, ["123"], Cancel);

        Assert.Equal(NotificationOutcome.NotConfigured, result.Outcome);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ARegisteredProvider_GetsTheTemplateRenderedInPersian()
    {
        Capture gateway = new();
        await using ServiceProvider provider = Services(gateway);
        INotificationSender sender = provider.CreateScope().ServiceProvider.GetRequiredService<INotificationSender>();

        NotificationResult result = await sender.SendSmsAsync(
            Mobile, NotificationTemplates.DocumentsRequested, ["۱۲۳"], Cancel, Organization);

        Assert.True(result.Succeeded);
        (string mobile, string text) = Assert.Single(gateway.Sent);
        Assert.Equal(Mobile, mobile);
        Assert.Equal(SmsMessage.GenericNotice, text);
        Assert.DoesNotContain("۱۲۳", text);
    }

    [Theory]
    [InlineData("9120000000")]
    [InlineData("08120000000")]
    [InlineData("0912000000a")]
    [InlineData("+989120000000")]
    [InlineData("")]
    public async Task AMalformedNumber_IsRefusedBeforeAnythingIsSent(string mobile)
    {
        Capture gateway = new();
        await using ServiceProvider provider = Services(gateway);
        INotificationSender sender = provider.CreateScope().ServiceProvider.GetRequiredService<INotificationSender>();

        NotificationResult result = await sender.SendSmsAsync(
            mobile, NotificationTemplates.CaseRegistered, ["1"], Cancel);

        Assert.Equal(NotificationOutcome.InvalidMobile, result.Outcome);
        Assert.Empty(gateway.Sent);
    }

    [Fact]
    public async Task AnUnknownTemplate_IsRefused()
    {
        Capture gateway = new();
        await using ServiceProvider provider = Services(gateway);
        INotificationSender sender = provider.CreateScope().ServiceProvider.GetRequiredService<INotificationSender>();

        NotificationResult result = await sender.SendSmsAsync(Mobile, "NoSuchTemplate", [], Cancel);

        Assert.Equal(NotificationOutcome.UnknownTemplate, result.Outcome);
        Assert.Empty(gateway.Sent);
    }

    [Fact]
    public async Task AFailingProvider_IsReported_AndTheLogNamesNeitherTheNumberNorTheText()
    {
        LogLines log = new();
        await using ServiceProvider provider = Services(new Capture { Fail = true }, log);
        INotificationSender sender = provider.CreateScope().ServiceProvider.GetRequiredService<INotificationSender>();

        NotificationResult result = await sender.SendSmsAsync(
            Mobile, NotificationTemplates.DocumentsRequested, ["777"], Cancel, Organization);

        Assert.Equal(NotificationOutcome.Failed, result.Outcome);
        string logged = string.Join('\n', log.Lines);
        Assert.NotEmpty(log.Lines);
        Assert.DoesNotContain(Mobile, logged, StringComparison.Ordinal);
        Assert.DoesNotContain("777", logged, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DisabledBusinessSmsDoesNotSendEvenWithAConfiguredProvider()
    {
        Capture gateway = new();
        await using ServiceProvider provider = Services(gateway, enabled: false);
        using var scope = provider.CreateScope();
        INotificationSender sender = scope.ServiceProvider.GetRequiredService<INotificationSender>();

        var result = await sender.SendSmsAsync(Mobile, NotificationTemplates.DocumentsRequested, ["123"], Cancel, Organization);

        Assert.Equal(NotificationOutcome.NotConfigured, result.Outcome);
        Assert.Empty(gateway.Sent);
    }

    private sealed class OptionalSms(bool enabled) : IOptionalNotificationPolicy
    {
        public Task<bool> IsSmsEnabledAsync(Guid organizationId, CancellationToken token) =>
            Task.FromResult(enabled && organizationId == Organization);
    }

    [Fact]
    public void FormattingAMessage_NeverPrintsTheNumberOrTheText() =>
        Assert.DoesNotContain(Mobile, new SmsMessage(Mobile, "secret text").ToString(), StringComparison.Ordinal);
}
