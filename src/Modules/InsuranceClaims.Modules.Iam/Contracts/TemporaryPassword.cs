namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// A password made for a member of staff by an administrator, in clear only here. It is shown once and
/// stored only as a hash. A class, so that formatting it prints nothing of it.
/// </summary>
public sealed class TemporaryPassword
{
    internal TemporaryPassword(Guid accountId, string value, DateTimeOffset expiresAt)
    {
        AccountId = accountId;
        Value = value;
        ExpiresAt = expiresAt;
    }

    public Guid AccountId { get; }

    public string Value { get; }

    public DateTimeOffset ExpiresAt { get; }
}
