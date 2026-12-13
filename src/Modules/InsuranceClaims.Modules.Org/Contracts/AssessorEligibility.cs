using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>Organizational eligibility for assessment. Case-specific qualifications are checked separately.</summary>
public interface IAssessorEligibility
{
    /// <summary>
    /// Checks the proposed account, or any eligible account if <paramref name="accountId"/> is null.
    /// The caller's transaction holds the authority read until its assessment operation finishes.
    /// </summary>
    Task<bool> HasEligibleAssessorAsync(
        Guid brokerageTenantId, Guid? accountId, DbTransaction transaction, CancellationToken cancellationToken);
}
