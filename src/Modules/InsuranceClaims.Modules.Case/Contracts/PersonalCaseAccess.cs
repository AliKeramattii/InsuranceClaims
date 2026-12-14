using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;

namespace InsuranceClaims.Modules.Case.Contracts;

/// <summary>Direct party authority from current case grants for the personal account and destination.</summary>
public interface IPersonalCaseAccess
{
    Task<PersonalCaseAuthority?> FindAsync(PersonalSessionScope scope, Guid caseId, CancellationToken token);

    /// <summary>Holds the case lock shared by case changes and grant approval/revocation.</summary>
    Task<PersonalCaseAuthority?> LockAsync(PersonalSessionScope scope, Guid caseId, DbTransaction transaction,
        CancellationToken token);
}

public sealed record PersonalCaseAuthority(string State, IReadOnlyDictionary<Guid, Guid> PartyGrants);
