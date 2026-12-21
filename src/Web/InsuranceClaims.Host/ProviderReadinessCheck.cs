using InsuranceClaims.Host.Locations;
using InsuranceClaims.Host.Messaging;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace InsuranceClaims.Host;

internal sealed class ProviderReadinessCheck(
    IConfiguration configuration, IOtpDelivery otp, ICaptchaVerifier captcha, IPrivateFileStore store,
    IFileScanner scanner, ISmsGateway sms, NeshanRequestBudget neshan, OutboxDispatcher outbox,
    Modules.Cfg.Contracts.IOptionalFeatureReadiness readiness) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        List<string> missing = [];
        if (!otp.IsConfigured) missing.Add("otp-delivery");
        if (!captcha.IsConfigured) missing.Add("captcha");
        if (!store.IsConfigured) missing.Add("private-storage");
        if (!scanner.IsConfigured) missing.Add("file-scanner");
        if (!sms.IsConfigured || !readiness.IsReady(PlatformFeatureActions.SmsNotifications)) missing.Add("notification-sms");
        if (NeshanAddressLookup.IsEnabled(configuration)
            && (!readiness.IsReady(PlatformFeatureActions.InteractiveNeshanMap)
                || !neshan.IsConfigured || NeshanAddressLookup.ReadKey(configuration, NeshanAddressLookup.SearchKey) is null
                || NeshanAddressLookup.ReadKey(configuration, NeshanAddressLookup.ReverseKey) is null))
        {
            missing.Add("neshan");
        }
        if (!configuration.GetValue<bool>("Outbox:DispatchEnabled") || (!outbox.HasExternalPublisher && !sms.IsConfigured))
        {
            missing.Add("outbox-delivery");
        }

        return Task.FromResult(missing.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded(string.Join(", ", missing)));
    }
}
