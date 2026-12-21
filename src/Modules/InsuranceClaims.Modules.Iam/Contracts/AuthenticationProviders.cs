namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// Delivers a one-time code to a phone. The implementation must never log the code or
/// keep it after delivery. Without a configured provider, sign-in is refused.
/// </summary>
public interface IOtpDelivery
{
    bool IsConfigured { get; }

    Task DeliverAsync(OtpDeliveryRequest request, CancellationToken cancellationToken);
}

/// <summary>A class rather than a record, so that formatting it cannot print the code.</summary>
public sealed class OtpDeliveryRequest(
    Guid phoneCredentialId, ReadOnlyMemory<byte> protectedPhone, string code, DateTimeOffset expiresAt)
{
    /// <summary>The reference used to protect the phone, ephemeral for personal OTP delivery.</summary>
    public Guid PhoneCredentialId => phoneCredentialId;

    /// <summary>The encrypted destination. Only a real provider can turn it into a destination.</summary>
    public ReadOnlyMemory<byte> ProtectedPhone => protectedPhone;

    public string Code => code;

    public DateTimeOffset ExpiresAt => expiresAt;
}

/// <summary>The anti-automation check of a staff sign-in (ADR-087). Without a provider, sign-in is refused.</summary>
public interface ICaptchaVerifier
{
    bool IsConfigured { get; }

    Task<bool> VerifyAsync(string response, CancellationToken cancellationToken);

    Task<bool> VerifyAsync(string response, string action, CancellationToken token) => VerifyAsync(response, token);
}

public interface IOtpTransport
{
    Task SubmitAsync(string destination, string code, DateTimeOffset expires, CancellationToken token);
}

public interface IVerifiedNotificationPhone
{
    Task<string?> CurrentAsync(Guid accountId, CancellationToken token);
}
