using InsuranceClaims.Client.Branding;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Shared.Persistence;

namespace InsuranceClaims.Host.Branding;

/// <summary>
/// The brands of this deployment, from configuration: the platform's under <c>Branding</c>, and one
/// per brokerage under <c>Branding:Brokerages:{key}</c>. The key is the brokerage's address before
/// sign-in (/b/{key}/sign-in); its <c>OrganizationId</c> selects the brand after sign-in. A brokerage
/// brand takes nothing from the platform's, so one brand is never shown with another's logo.
/// </summary>
internal sealed class BrandCatalog(IConfiguration configuration, IServiceProvider services) : IOrganizationBrandSource
{
    private const string Platform = "Branding";

    private const string Brokerages = "Branding:Brokerages";

    /// <summary>The brand for the address that was asked for; the platform's for any other.</summary>
    internal Task<OrganizationBrand> ForPathAsync(PathString path, CancellationToken cancellationToken)
    {
        if (path.Value?.Split('/') is [_, "b", string key, "sign-in", ..] && BrandSettings.IsKey(key)
            && configuration.GetSection($"{Brokerages}:{key}") is var section && section.Exists())
        {
            Guid? organizationId = Guid.TryParse(section["OrganizationId"], out Guid owner) ? owner : null;
            return ApplyPublicationAsync(Read(section, key), organizationId, cancellationToken);
        }

        return Task.FromResult(Read(configuration.GetSection(Platform), null));
    }

    public Task<OrganizationBrand> ForAsync(Guid? organizationId, CancellationToken cancellationToken)
    {
        if (organizationId is Guid wanted)
        {
            foreach (IConfigurationSection section in configuration.GetSection(Brokerages).GetChildren())
            {
                if (BrandSettings.IsKey(section.Key)
                    && Guid.TryParse(section["OrganizationId"], out Guid owner) && owner == wanted)
                {
                    return ApplyPublicationAsync(Read(section, section.Key), neededOrganization: wanted, cancellationToken);
                }
            }
        }

        return ApplyPublicationAsync(Read(configuration.GetSection(Platform), null), organizationId, cancellationToken);
    }

    private async Task<OrganizationBrand> ApplyPublicationAsync(
        OrganizationBrand brand, Guid? neededOrganization, CancellationToken cancellationToken)
    {
        if (neededOrganization is not Guid organizationId
            || string.IsNullOrWhiteSpace(configuration.GetConnectionString(ModulePersistence.ConnectionStringName)))
        {
            return brand;
        }

        BrandColors? published = await services.GetRequiredService<IPublishedBrandColors>()
            .ForOrganizationAsync(organizationId, cancellationToken);
        return published is null ? brand : brand with
        {
            PrimaryColor = published.PrimaryColor,
            AccentColor = published.AccentColor,
        };
    }

    private static OrganizationBrand Read(IConfigurationSection section, string? key) =>
        new(key, section["ProductName"], section["LogoPath"], section["PrimaryColor"], section["AccentColor"]);
}
