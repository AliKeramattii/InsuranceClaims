namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>Staff accounts as other modules may know them: an identifier and a login, nothing else.</summary>
public interface IStaffAccountDirectory
{
    /// <summary>The active account that signs in with this login, or null.</summary>
    Task<Guid?> FindActiveAccountAsync(string loginIdentifier, CancellationToken cancellationToken);

    /// <summary>True while any credential that is not revoked uses the login.</summary>
    Task<bool> IsLoginInUseAsync(string loginIdentifier, CancellationToken cancellationToken);

    /// <summary>The login of each of these accounts; an account without one is left out.</summary>
    Task<IReadOnlyDictionary<Guid, string>> FindLoginsAsync(
        IReadOnlyCollection<Guid> accountIds, CancellationToken cancellationToken);
}
