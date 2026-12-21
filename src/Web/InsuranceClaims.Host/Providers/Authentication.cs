using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Rpt.Contracts;

namespace InsuranceClaims.Host.Providers;

internal sealed class OtpTransport(Gateway gateway) : IOtpTransport
{
    public async Task SubmitAsync(string destination, string code, DateTimeOffset expires, CancellationToken token)
    {
        var result = await gateway.PostAsync("v1/otp", JsonContent.Create(new { destination, code, expires }), token, Guid.NewGuid());
        if (Gateway.Field(result, "status") is not ("accepted" or "delivered"))
            throw new InvalidOperationException("OTP submission not confirmed.");
    }
}

internal sealed class Captcha(Gateway gateway, IHttpContextAccessor context, TimeProvider clock) : ICaptchaVerifier
{
    public bool IsConfigured => true;
    public Task<bool> VerifyAsync(string response, CancellationToken token) => Task.FromResult(false);

    public async Task<bool> VerifyAsync(string response, string action, CancellationToken token)
    {
        string? host = context.HttpContext?.Request.Host.Host;
        if (string.IsNullOrEmpty(host) || action is not ("signin" or "fresh") || response is not { Length: > 0 and <= 4096 }
            || response.Trim() == "dev-captcha-pass" || response.Any(char.IsControl)) return false;
        try
        {
            // The gateway must consume the challenge atomically across all instances.
            var result = await gateway.PostAsync("v1/captcha/consume", JsonContent.Create(new { response, action, host }), token);
            var now = clock.GetUtcNow();
            return Gateway.Field(result, "status") == "consumed" && Gateway.Field(result, "action") == action
                && host.Equals(Gateway.Field(result, "host"), StringComparison.OrdinalIgnoreCase)
                && result.TryGetProperty("issuedAt", out var date) && date.ValueKind == System.Text.Json.JsonValueKind.String
                && date.TryGetDateTimeOffset(out var issued) && issued <= now && issued > now.AddMinutes(-5);
        }
        catch (InvalidOperationException) { return false; }
    }
}

internal sealed class BusinessSms(Gateway gateway) : ISmsGateway
{
    public bool IsConfigured => true;

    public async Task SendAsync(SmsMessage message, CancellationToken token)
    {
        if (message.DeliveryId is not Guid id || id == Guid.Empty || message.Text != SmsMessage.GenericNotice)
            throw new InvalidOperationException("Only authorized outbox messages can be sent.");
        var result = await gateway.PostAsync("v1/notices", JsonContent.Create(new { destination = message.Mobile,
            text = SmsMessage.GenericNotice }), token, id);
        message.Receipt = Gateway.Field(result, "status") switch
        {
            "accepted" => "Accepted", "delivered" => "Delivered", "rejected" => "Failed",
            _ => throw new InvalidOperationException("Unconfirmed submission."),
        };
    }
}

internal sealed class ReleaseAuthority(Gateway gateway) : IReportReleaseAuthority
{
    public async Task<bool> AllowsAsync(ReportRelease release, CancellationToken token)
    {
        try
        {
            var nonce = Guid.NewGuid().ToString("N");
            var result = await gateway.PostAsync("v1/report-authority", JsonContent.Create(new { nonce, release }), token);
            return Gateway.Field(result, "status") == "authorized" && Gateway.Field(result, "nonce") == nonce
                && Gateway.Field(result, "template") == release.Template;
        }
        catch (InvalidOperationException) { return false; }
    }
}
