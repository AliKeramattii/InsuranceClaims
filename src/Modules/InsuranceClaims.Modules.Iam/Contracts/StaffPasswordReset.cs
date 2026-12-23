using System.Data.Common;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// Replaces the password of an existing staff login: by an operator command, after a one-time code
/// for its verified phone, or with a temporary one at the request of an administrator.
/// </summary>
public interface IStaffPasswordReset
{
    /// <summary>Names of the settings or providers still missing. Empty when a reset can start.</summary>
    IReadOnlyList<string> MissingConfiguration { get; }

    /// <summary>
    /// Hashes the new password and sends a code to the phone already verified for the login. Nothing is
    /// stored. Null, and no code, unless the account and its staff login are active and have such a phone.
    /// </summary>
    Task<PendingPasswordReset?> SendPhoneCodeAsync(
        string loginIdentifier, string newPassword, CancellationToken cancellationToken);

    /// <summary>
    /// In the given transaction: stores the new hash, clears the failed attempts and the lock, ends
    /// every session and open sign-in code of the account, and writes the audit records. False if the
    /// account can no longer be reset, or is a platform administrator and no owner approval is given; the
    /// caller must then not commit. Throws unless the code has been confirmed.
    /// </summary>
    /// <param name="operatorId">Who ran the command, for the audit records; null in Development.</param>
    /// <param name="ownerApprovalId">The platform owner's approval, for a platform administrator (ADR-083).</param>
    Task<bool> ApplyAsync(DbTransaction transaction, PendingPasswordReset reset, CancellationToken cancellationToken,
        string? operatorId = null, Guid? ownerApprovalId = null);

    /// <summary>
    /// In the given transaction: replaces the password by a temporary one and ends every session and open
    /// code of the account. The caller has checked its own authority and writes the audit record. Null, and
    /// nothing written, for an account that is not active, has no phone or holds a platform role.
    /// </summary>
    Task<TemporaryPassword?> IssueTemporaryAsync(
        DbTransaction transaction, Guid accountId, CancellationToken cancellationToken);
}

/// <summary>
/// A new password that is not stored yet. It holds the hash, never the clear value. A class, so that
/// formatting it prints nothing of it.
/// </summary>
public sealed class PendingPasswordReset
{
    /// <summary>Wrong codes after which this reset is finished.</summary>
    public const int MaxAttempts = OperatorCode.MaxAttempts;

    private readonly OperatorCode code;

    internal PendingPasswordReset(
        Guid accountId,
        Guid staffCredentialId,
        bool isPlatformAdministrator,
        string passwordVerifier,
        string code,
        DateTimeOffset expiresAt,
        TimeProvider clock)
    {
        AccountId = accountId;
        StaffCredentialId = staffCredentialId;
        IsPlatformAdministrator = isPlatformAdministrator;
        PasswordVerifier = passwordVerifier;
        this.code = new OperatorCode(code, expiresAt, clock);
    }

    /// <summary>True when the reset also needs the platform owner's approval.</summary>
    public bool IsPlatformAdministrator { get; }

    public bool PhoneConfirmed => code.ConfirmedAt is not null;

    /// <summary>False once the code has expired or too many wrong ones were tried.</summary>
    public bool CanStillBeConfirmed => code.CanStillBeConfirmed;

    internal Guid AccountId { get; }

    internal Guid StaffCredentialId { get; }

    internal string PasswordVerifier { get; }

    public bool ConfirmPhone(string typedCode) => code.Confirm(typedCode);
}
