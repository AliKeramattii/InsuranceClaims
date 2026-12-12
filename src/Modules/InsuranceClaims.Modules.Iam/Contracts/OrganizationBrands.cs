namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// The brand to show a signed-in member, chosen by the organization of the session. The host answers
/// it from its configuration. A brand is appearance only: it grants nothing (ADR-024).
/// </summary>
public interface IOrganizationBrandSource
{
    /// <summary>The organization's own brand, or the platform's when it has none.</summary>
    OrganizationBrand For(Guid? organizationId);
}

public sealed record OrganizationBrand(
    string? Key, string? ProductName, string? LogoPath, string? PrimaryColor, string? AccentColor);
