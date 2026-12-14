namespace InsuranceClaims.Modules.Cfg.Contracts;

public sealed record BrandColors(string PrimaryColor, string AccentColor);

/// <summary>Public appearance for the organization already resolved by the host.</summary>
public interface IPublishedBrandColors
{
    /// <summary>Null before first publication. A published reset returns the Industrial defaults.</summary>
    Task<BrandColors?> ForOrganizationAsync(Guid organizationId, CancellationToken cancellationToken);
    Task<BrandColors?> ForTenantAsync(Guid tenantId, Guid organizationId, CancellationToken cancellationToken);
}
