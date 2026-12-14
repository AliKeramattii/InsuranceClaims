namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>Resolves a brokerage's immutable tenant key without a host routing or membership decision.</summary>
public interface IBrokerageTenantDirectory
{
    Task<Guid?> FindTenantAsync(Guid organizationId, CancellationToken cancellationToken);
}
