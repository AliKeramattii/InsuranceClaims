using System.Data.Common;
using System.Security.Cryptography;
using System.Text;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// Creates staff accounts. An operator command proves the phone first; an administrator's request
/// leaves that to the member of staff, who cannot sign in before doing so.
/// </summary>
public interface IStaffEnrollment
{
    /// <summary>Names of the settings or providers still missing. Empty when enrollment can start.</summary>
    IReadOnlyList<string> MissingConfiguration { get; }

    /// <summary>The number in international form, or null if it is not a phone number.</summary>
    string? NormalizePhone(string typed);

    /// <summary>The keyed digest under which a number is stored, to recognize a repeated request.</summary>
    byte[] PhoneDigest(string normalizedPhone);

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

    /// <summary>
    /// Writes, in the given transaction, an account with a temporary password and an unproved phone.
    /// Null, and nothing written, when the login is in use or the phone is the creator's own.
    /// </summary>
    Task<TemporaryPassword?> CreateWithTemporaryPasswordAsync(
        DbTransaction transaction, Guid creatorAccountId, string loginIdentifier, string normalizedPhone,
        CancellationToken cancellationToken);
}

/// <summary>
/// An account that does not exist yet. It holds the password hash and the encrypted phone, never the
/// clear values. A class, so that formatting it prints nothing of it.
/// </summary>
public sealed class PendingEnrollment
{
    /// <summary>Wrong codes after which this enrollment is finished.</summary>
    public const int MaxAttempts = OperatorCode.MaxAttempts;

    private readonly OperatorCode code;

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
        this.code = new OperatorCode(code, expiresAt, clock);
    }

    public Guid AccountId { get; } = Guid.NewGuid();

    public bool PhoneConfirmed => code.ConfirmedAt is not null;

    /// <summary>False once the code has expired or too many wrong ones were tried.</summary>
    public bool CanStillBeConfirmed => code.CanStillBeConfirmed;

    internal string LoginIdentifierKey { get; }

    internal string PasswordVerifier { get; }

    internal Guid PhoneCredentialId { get; }

    internal byte[] ProtectedPhone { get; }

    internal byte[] PhoneKey { get; }

    internal DateTimeOffset? ConfirmedAt => code.ConfirmedAt;

    public bool ConfirmPhone(string typedCode) => code.Confirm(typedCode);
}

/// <summary>
/// The one-time code of an operator command, held in memory while the command runs. It is confirmed
/// once, before it expires, and is dead after five wrong tries.
/// </summary>
internal sealed class OperatorCode(string code, DateTimeOffset expiresAt, TimeProvider clock)
{
    internal const int MaxAttempts = 5;

    private readonly byte[] expected = Encoding.ASCII.GetBytes(code);
    private int failures;

    internal DateTimeOffset? ConfirmedAt { get; private set; }

    internal bool CanStillBeConfirmed =>
        ConfirmedAt is null && failures < MaxAttempts && clock.GetUtcNow() < expiresAt;

    internal bool Confirm(string typedCode)
    {
        ArgumentNullException.ThrowIfNull(typedCode);
        if (!CanStillBeConfirmed)
        {
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(typedCode)))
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
