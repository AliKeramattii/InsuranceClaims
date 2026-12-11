using System.Data.Common;
using System.Security.Cryptography;
using System.Text;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// Creates a staff account whose phone has been proved by a one-time code. Used by the one-time
/// bootstrap of the first administrator; there is no endpoint for it.
/// </summary>
public interface IStaffEnrollment
{
    /// <summary>Names of the settings or providers still missing. Empty when enrollment can start.</summary>
    IReadOnlyList<string> MissingConfiguration { get; }

    /// <summary>The number in international form, or null if it is not a phone number.</summary>
    string? NormalizePhone(string typed);

    /// <summary>
    /// Hashes the password, encrypts the number and sends a code to it. Nothing is stored.
    /// </summary>
    Task<PendingEnrollment> SendPhoneCodeAsync(
        string loginIdentifier, string password, string normalizedPhone, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the account, its password hash and its encrypted phone in the given transaction.
    /// Throws unless the code has been confirmed.
    /// </summary>
    Task CreateAccountAsync(
        DbTransaction transaction, PendingEnrollment enrollment, CancellationToken cancellationToken);
}

/// <summary>
/// An account that does not exist yet. It holds the password hash and the encrypted phone, never the
/// clear values. A class, so that formatting it prints nothing of it.
/// </summary>
public sealed class PendingEnrollment
{
    /// <summary>Wrong codes after which this enrollment is finished.</summary>
    public const int MaxAttempts = 5;

    private readonly byte[] code;
    private readonly TimeProvider clock;
    private readonly DateTimeOffset expiresAt;
    private int failures;

    internal PendingEnrollment(
        string loginIdentifierKey,
        string passwordVerifier,
        Guid phoneCredentialId,
        byte[] protectedPhone,
        byte[] phoneKey,
        string code,
        DateTimeOffset expiresAt,
        TimeProvider clock)
    {
        LoginIdentifierKey = loginIdentifierKey;
        PasswordVerifier = passwordVerifier;
        PhoneCredentialId = phoneCredentialId;
        ProtectedPhone = protectedPhone;
        PhoneKey = phoneKey;
        this.code = Encoding.ASCII.GetBytes(code);
        this.expiresAt = expiresAt;
        this.clock = clock;
    }

    public Guid AccountId { get; } = Guid.NewGuid();

    public bool PhoneConfirmed => ConfirmedAt is not null;

    /// <summary>False once the code has expired or too many wrong ones were tried.</summary>
    public bool CanStillBeConfirmed => !PhoneConfirmed && failures < MaxAttempts && clock.GetUtcNow() < expiresAt;

    internal string LoginIdentifierKey { get; }

    internal string PasswordVerifier { get; }

    internal Guid PhoneCredentialId { get; }

    internal byte[] ProtectedPhone { get; }

    internal byte[] PhoneKey { get; }

    internal DateTimeOffset? ConfirmedAt { get; private set; }

    public bool ConfirmPhone(string typedCode)
    {
        ArgumentNullException.ThrowIfNull(typedCode);
        if (!CanStillBeConfirmed)
        {
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(code, Encoding.ASCII.GetBytes(typedCode)))
        {
            failures++;
            return false;
        }

        ConfirmedAt = clock.GetUtcNow();
        return true;
    }
}

/// <summary>Reads whether something is already on record, whoever it belongs to.</summary>
public interface IAuditHistory
{
    Task<bool> HasRecordAsync(DbTransaction transaction, string actionCode, CancellationToken cancellationToken);
}
