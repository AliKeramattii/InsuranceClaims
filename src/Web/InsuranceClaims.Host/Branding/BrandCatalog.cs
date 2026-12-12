using InsuranceClaims.Client.Branding;
using InsuranceClaims.Modules.Iam.Contracts;

namespace InsuranceClaims.Host.Branding;

/// <summary>
/// The brands of this deployment, from configuration: the platform's under <c>Branding</c>, and one
/// per brokerage under <c>Branding:Brokerages:{key}</c>. The key is the brokerage's address before
/// sign-in (/b/{key}/sign-in); its <c>OrganizationId</c> selects the brand after sign-in. A brokerage
/// brand takes nothing from the platform's, so one brand is never shown with another's logo.
/// </summary>
internal sealed class BrandCatalog(IConfiguration configuration) : IOrganizationBrandSource
{
    private const string Platform = "Branding";

    private const string Brokerages = "Branding:Brokerages";

    /// <summary>The brand for the address that was asked for; the platform's for any other.</summary>
    internal OrganizationBrand ForPath(PathString path) =>
        path.Value?.Split('/') is [_, "b", string key, "sign-in", ..] && BrandSettings.IsKey(key)
            && configuration.GetSection($"{Brokerages}:{key}") is var section && section.Exists()
                ? Read(section, key)
                : Read(configuration.GetSection(Platform), null);

    public OrganizationBrand For(Guid? organizationId)
    {
        if (organizationId is Guid wanted)
        {
            foreach (IConfigurationSection section in configuration.GetSection(Brokerages).GetChildren())
            {
                if (BrandSettings.IsKey(section.Key)
                    && Guid.TryParse(section["OrganizationId"], out Guid owner) && owner == wanted)
                {
                    return Read(section, section.Key);
                }
            }
        }

        return Read(configuration.GetSection(Platform), null);
    }

    private static OrganizationBrand Read(IConfigurationSection section, string? key) =>
        new(key, section["ProductName"], section["LogoPath"], section["PrimaryColor"], section["AccentColor"]);
}
