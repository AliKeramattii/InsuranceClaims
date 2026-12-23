using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.Data.SqlClient;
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

    public byte[] PhoneDigest(string normalizedPhone) => phones.LookupKey(normalizedPhone);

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

        await using IamDbContext database = await JoinAsync(transaction, cancellationToken);
        AddAccount(
            database, enrollment.AccountId, enrollment.LoginIdentifierKey, enrollment.PasswordVerifier, null,
            enrollment.PhoneCredentialId, enrollment.ProtectedPhone, enrollment.PhoneKey, confirmedAt);
        await database.SaveChangesAsync(cancellationToken);
    }

    public async Task<TemporaryPassword?> CreateWithTemporaryPasswordAsync(
        DbTransaction transaction, Guid creatorAccountId, string loginIdentifier, string normalizedPhone,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(loginIdentifier);
        ArgumentNullException.ThrowIfNull(normalizedPhone);

        string login = StaffSignIn.NormalizeLogin(loginIdentifier);
        byte[] phoneKey = phones.LookupKey(normalizedPhone);
        await using IamDbContext database = await JoinAsync(transaction, cancellationToken);
        // A creator who could receive the code would hold a second identity with other roles.
        if (await database.StaffCredentials.AnyAsync(x => x.LoginIdentifierKey == login && x.RevokedAt == null, cancellationToken)
            || await database.PhoneCredentials.AnyAsync(
                x => x.AccountId == creatorAccountId && x.NormalizedPhoneKey == phoneKey, cancellationToken))
        {
            return null;
        }

        TemporaryPassword password = new(
            Guid.NewGuid(), Passwords.NewTemporary(), clock.GetUtcNow() + AuthenticationPolicy.TemporaryPasswordLifetime);
        Guid phoneCredentialId = Guid.NewGuid();
        AddAccount(
            database, password.AccountId, login, passwords.Hash(password.Value), password.ExpiresAt,
            phoneCredentialId, phones.Protect(phoneCredentialId, normalizedPhone), phoneKey, null);
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Another request took the login since it was looked up.
            return null;
        }

        return password;
    }

    private void AddAccount(
        IamDbContext database, Guid accountId, string login, string passwordVerifier, DateTimeOffset? temporaryUntil,
        Guid phoneCredentialId, byte[] protectedPhone, byte[] phoneKey, DateTimeOffset? phoneVerifiedAt)
    {
        DateTimeOffset now = clock.GetUtcNow();
        database.Add(new Account
        {
            AccountId = accountId,
            AccountStatus = Active,
            SecurityGeneration = 1,
            CreatedAt = now,
        });
        database.Add(new StaffCredential
        {
            StaffCredentialId = Guid.NewGuid(),
            AccountId = accountId,
            LoginIdentifierKey = login,
            CredentialState = Active,
            PasswordVerifier = passwordVerifier,
            TemporaryPasswordExpiresAt = temporaryUntil,
            FactorVersion = 1,
            ChangedAt = now,
        });
        database.Add(new PhoneCredential
        {
            PhoneCredentialId = phoneCredentialId,
            AccountId = accountId,
            ProtectedPhone = protectedPhone,
            NormalizedPhoneKey = phoneKey,
            BindingState = "Current",
            VerifiedAt = phoneVerifiedAt,
            ValidFrom = now,
        });
    }

    private static async Task<IamDbContext> JoinAsync(DbTransaction transaction, CancellationToken cancellationToken)
    {
        IamDbContext database = IamDbContext.Create(transaction.Connection
            ?? throw new InvalidOperationException("The transaction has already ended."));
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        return database;
    }
}
