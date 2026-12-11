using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal sealed class StaffEnrollment(
    Passwords passwords,
    OtpCodes codes,
    PhoneProtector phones,
    IOtpDelivery delivery,
    TimeProvider clock) : IStaffEnrollment
{
    private const string Active = "Active";

    public IReadOnlyList<string> MissingConfiguration
    {
        get
        {
            List<string> missing = [];
            if (!delivery.IsConfigured)
            {
                missing.Add("an OTP delivery provider");
            }

            if (!codes.IsConfigured)
            {
                missing.Add(OtpCodes.KeySetting);
            }

            if (!phones.IsConfigured)
            {
                missing.Add(PhoneProtector.KeySetting);
            }

            return missing;
        }
    }

    public string? NormalizePhone(string typed) => PhoneNumbers.Normalize(typed);

    public async Task<PendingEnrollment> SendPhoneCodeAsync(
        string loginIdentifier, string password, string normalizedPhone, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(loginIdentifier);
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(normalizedPhone);

        Guid phoneCredentialId = Guid.NewGuid();
        byte[] protectedPhone = phones.Protect(phoneCredentialId, normalizedPhone);
        string code = OtpCodes.NewCode();
        DateTimeOffset expiresAt = clock.GetUtcNow() + AuthenticationPolicy.OtpLifetime;
        PendingEnrollment enrollment = new(
            StaffSignIn.NormalizeLogin(loginIdentifier),
            passwords.Hash(password),
            phoneCredentialId,
            protectedPhone,
            phones.LookupKey(normalizedPhone),
            code,
            expiresAt,
            clock);

        await delivery.DeliverAsync(
            new OtpDeliveryRequest(phoneCredentialId, protectedPhone, code, expiresAt), cancellationToken);
        return enrollment;
    }

    public async Task CreateAccountAsync(
        DbTransaction transaction, PendingEnrollment enrollment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(enrollment);
        if (enrollment.ConfirmedAt is not DateTimeOffset confirmedAt)
        {
            throw new InvalidOperationException("The phone has not been confirmed.");
        }

        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The transaction has already ended.");
        await using IamDbContext database = IamDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);

        DateTimeOffset now = clock.GetUtcNow();
        database.Add(new Account
        {
            AccountId = enrollment.AccountId,
            AccountStatus = Active,
            SecurityGeneration = 1,
            CreatedAt = now,
        });
        database.Add(new StaffCredential
        {
            StaffCredentialId = Guid.NewGuid(),
            AccountId = enrollment.AccountId,
            LoginIdentifierKey = enrollment.LoginIdentifierKey,
            CredentialState = Active,
            PasswordVerifier = enrollment.PasswordVerifier,
            FactorVersion = 1,
            ChangedAt = now,
        });
        database.Add(new PhoneCredential
        {
            PhoneCredentialId = enrollment.PhoneCredentialId,
            AccountId = enrollment.AccountId,
            ProtectedPhone = enrollment.ProtectedPhone,
            NormalizedPhoneKey = enrollment.PhoneKey,
            BindingState = "Current",
            VerifiedAt = confirmedAt,
            ValidFrom = now,
        });
        await database.SaveChangesAsync(cancellationToken);
    }
}
