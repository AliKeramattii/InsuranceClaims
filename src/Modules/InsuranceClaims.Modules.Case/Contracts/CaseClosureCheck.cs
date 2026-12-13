namespace InsuranceClaims.Modules.Case.Contracts;

/// <summary>Reads advisory closure blockers for an already authorized case in the current tenant.</summary>
public interface ICaseClosureCheck
{
    Task<IReadOnlyList<string>> ListBlockersAsync(Guid caseId, CancellationToken cancellationToken);
}
