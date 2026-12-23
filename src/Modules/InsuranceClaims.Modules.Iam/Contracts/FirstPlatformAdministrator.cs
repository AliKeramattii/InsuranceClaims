using System.Data.Common;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// The first grant of the platform role (ADR-083). Used by one operator command; there is no endpoint.
/// </summary>
public interface IFirstPlatformAdministrator
{
    /// <summary>True once any platform role grant has been written, whatever its state now.</summary>
    Task<bool> ExistsAsync(DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>Gives the role to an account written in the same transaction, and returns the grant.</summary>
    Task<Guid> GrantAsync(
        DbTransaction transaction, Guid accountId, PlatformAuthorityReferences references, CancellationToken cancellationToken);
}

/// <summary>Where the decision, the owner's approval and the proof of identity are kept. None may be empty.</summary>
public sealed record PlatformAuthorityReferences(
    Guid AuthorityDecisionId, Guid OwnerApprovalEvidenceId, Guid IdentityEvidenceId);
