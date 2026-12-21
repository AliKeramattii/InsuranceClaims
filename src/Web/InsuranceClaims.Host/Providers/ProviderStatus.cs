using System.Security.Claims;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Rpt.Contracts;

namespace InsuranceClaims.Host.Providers;

internal static class ProviderStatus
{
    private sealed record Status(string Service, bool Configured, bool Development = false);

    internal static async Task<IResult> ReadAsync(HttpContext http, IDisclosureAudit audit, IConfiguration settings,
        IOtpDelivery otp, ICaptchaVerifier captcha, IPrivateFileStore storage, IFileScanner scanner,
        ISmsGateway sms, IOptionalFeatureReadiness readiness, CancellationToken token)
    {
        var account = Guid.Parse(http.User.FindFirstValue(SessionClaimTypes.AccountId)!);
        await audit.RecordDisclosureAsync(new AuditEffect("PlatformProvider.Read", account, null, null,
            "ProviderConfiguration", Guid.Empty), token);
        http.Response.Headers.CacheControl = "private, no-store";
        bool On(string key) => settings.GetValue<bool>(key);
        Status[] items =
        [
            new("OtpDelivery", otp.IsConfigured, On("Authentication:UseDevelopmentOtpSink") || On("Authentication:UseDevConsoleOtp")),
            new("Captcha", captcha.IsConfigured, On("Authentication:UseDevTestCaptcha")),
            new("PrivateStorage", storage.IsConfigured, On("Files:UseDevLocalStore")),
            new("Scanner", scanner.IsConfigured, On("Files:UseDevScanner")),
            new("Outbox", On("Outbox:DispatchEnabled")),
            new("SmsNotifications", sms.IsConfigured && readiness.IsReady(PlatformFeatureActions.SmsNotifications)),
            new("InteractiveNeshanMap", readiness.IsReady(PlatformFeatureActions.InteractiveNeshanMap)),
            new("ReportAuthority", http.RequestServices.GetService<IReportReleaseAuthority>() != null),
            new("ExcelReportExport", readiness.IsReady(PlatformFeatureActions.ExcelReportExport)),
            new("PdfReportExport", readiness.IsReady(PlatformFeatureActions.PdfReportExport)),
        ];
        return Results.Ok(new { items });
    }
}
