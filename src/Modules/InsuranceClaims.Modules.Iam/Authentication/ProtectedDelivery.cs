using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal sealed class ProtectedDelivery(PhoneProtector phones, IOtpTransport transport, TimeProvider clock) : IOtpDelivery
{
    public bool IsConfigured => phones.IsConfigured;

    public Task DeliverAsync(OtpDeliveryRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.ExpiresAt <= clock.GetUtcNow()) throw new InvalidOperationException("Expired challenge.");
        var number = phones.Unprotect(request.PhoneCredentialId, request.ProtectedPhone.Span);
        return transport.SubmitAsync(PhoneNumbers.Normalize(number) ?? throw new InvalidOperationException("Invalid destination."),
            request.Code, request.ExpiresAt, cancellationToken);
    }
}

internal sealed class VerifiedNotificationPhone(IamDbContext database, PhoneProtector phones, TimeProvider clock)
    : IVerifiedNotificationPhone
{
    public async Task<string?> CurrentAsync(Guid accountId, CancellationToken token)
    {
        var now = clock.GetUtcNow();
        var rows = await database.PhoneCredentials.AsNoTracking()
            .Where(x => x.AccountId == accountId && x.BindingState == "Current" && x.VerifiedAt <= now
                && x.ValidFrom <= now && x.RevokedAt == null
                && database.Accounts.Any(a => a.AccountId == accountId && a.AccountStatus == "Active"))
            .Take(2).ToListAsync(token);
        if (rows.Count != 1) return null;
        string number = phones.Unprotect(rows[0].PhoneCredentialId, rows[0].ProtectedPhone);
        return number.Length == 13 && number.StartsWith("+989", StringComparison.Ordinal)
            && number[1..].All(char.IsAsciiDigit) ? "0" + number[3..] : null;
    }
}
