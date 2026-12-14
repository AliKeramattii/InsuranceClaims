using InsuranceClaims.Client.Branding;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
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

    internal Task<OrganizationBrand> ForRequestAsync(HttpContext http)
    {
        if (http.Features.Get<PersonalTenantContext>() is { } destination)
        {
            http.Response.Headers.CacheControl = "no-store";
            return ForTenantAsync(destination, http.RequestAborted);
        }

        PathString path = http.Request.Path;
        if (path.Value?.Split('/') is [_, "b", string key, "sign-in", ..] && BrandSettings.IsKey(key)
            && configuration.GetSection($"{Brokerages}:{key}") is var section && section.Exists())
        {
            Guid? organizationId = Guid.TryParse(section["OrganizationId"], out Guid owner) ? owner : null;
            return ApplyPublicationAsync(Read(section, key), organizationId, http.RequestAborted);
        }

        return Task.FromResult(Read(configuration.GetSection(Platform), null));
    }

    public Task<OrganizationBrand> ForAsync(Guid? organizationId, CancellationToken cancellationToken) =>
        ApplyPublicationAsync(
            (organizationId is Guid owner ? FindBrokerage(owner) : null) ?? Read(configuration.GetSection(Platform), null),
            organizationId, cancellationToken);

    public Task<OrganizationBrand> ForTenantAsync(PersonalTenantContext tenant, CancellationToken cancellationToken)
    {
        OrganizationBrand brand = FindBrokerage(tenant.OrganizationId)
            ?? new(null, tenant.DisplayName, null, null, null);
        return ApplyPublicationAsync(brand, tenant.OrganizationId, cancellationToken, tenant.TenantId);
    }

    internal Guid? FindPathOrganization(string key) =>
        BrandSettings.IsKey(key) && Guid.TryParse(configuration[$"{Brokerages}:{key}:OrganizationId"], out Guid owner)
            && owner != Guid.Empty ? owner : null;

    internal bool CanServeAsset(TenantDomainDestination destination, PathString path)
    {
        if (string.Equals(FindBrokerage(destination.OrganizationId)?.LogoPath, path.Value,
            StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return !path.StartsWithSegments("/brands")
            && !string.Equals(configuration[$"{Platform}:LogoPath"], path.Value, StringComparison.OrdinalIgnoreCase)
            && !configuration.GetSection(Brokerages).GetChildren().Any(section =>
                string.Equals(section["LogoPath"], path.Value, StringComparison.OrdinalIgnoreCase));
    }

    private OrganizationBrand? FindBrokerage(Guid organizationId) =>
        configuration.GetSection(Brokerages).GetChildren()
            .Where(section => BrandSettings.IsKey(section.Key)
                && Guid.TryParse(section["OrganizationId"], out Guid owner) && owner == organizationId)
            .Select(section => Read(section, section.Key)).FirstOrDefault();

    private async Task<OrganizationBrand> ApplyPublicationAsync(
        OrganizationBrand brand, Guid? neededOrganization, CancellationToken cancellationToken, Guid? tenantId = null)
    {
        if (neededOrganization is not Guid organizationId
            || string.IsNullOrWhiteSpace(configuration.GetConnectionString(ModulePersistence.ConnectionStringName)))
        {
            return brand;
        }

        IPublishedBrandColors colors = services.GetRequiredService<IPublishedBrandColors>();
        BrandColors? published = tenantId is Guid owner
            ? await colors.ForTenantAsync(owner, organizationId, cancellationToken)
            : await colors.ForOrganizationAsync(organizationId, cancellationToken);
        return published is null ? brand : brand with
        {
            PrimaryColor = published.PrimaryColor,
            AccentColor = published.AccentColor,
        };
    }

    private static OrganizationBrand Read(IConfigurationSection section, string? key) =>
        new(key, section["ProductName"], section["LogoPath"], section["PrimaryColor"], section["AccentColor"]);
}
