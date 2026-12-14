namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// The brand to show a signed-in member, chosen by the organization of the session.
/// A brand is appearance only: it grants nothing (ADR-024).
/// </summary>
public interface IOrganizationBrandSource
{
    /// <summary>The organization's own brand, or the platform's when it has none.</summary>
    Task<OrganizationBrand> ForAsync(Guid? organizationId, CancellationToken cancellationToken);
    Task<OrganizationBrand> ForTenantAsync(PersonalTenantContext tenant, CancellationToken cancellationToken);
}

public sealed record OrganizationBrand(
    string? Key, string? ProductName, string? LogoPath, string? PrimaryColor, string? AccentColor);
