using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Cfg.Persistence;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Cfg.Branding;

internal sealed class PublishedBrandColors(CfgDbContext database) : IPublishedBrandColors
{
    // This public-data projection can be used before authentication. The caller first resolves
    // the organization's configured address. Neither a draft nor its approval history is selected.
    public Task<BrandColors?> ForOrganizationAsync(Guid organizationId, CancellationToken cancellationToken) =>
        FindAsync(organizationId, null, cancellationToken);

    public Task<BrandColors?> ForTenantAsync(Guid tenantId, Guid organizationId, CancellationToken cancellationToken) =>
        FindAsync(organizationId, tenantId, cancellationToken);

    private async Task<BrandColors?> FindAsync(Guid organizationId, Guid? tenantId, CancellationToken cancellationToken)
    {
        BrandColors? colors = await (
            from profile in database.Profiles.IgnoreQueryFilters([TenantIsolation.FilterName])
            join publication in database.Publications.IgnoreQueryFilters([TenantIsolation.FilterName])
                on new { profile.OwnerTenantId, Version = profile.PublishedVersion }
                equals new { publication.OwnerTenantId, publication.Version }
            where profile.OrganizationId == organizationId && (tenantId == null || profile.OwnerTenantId == tenantId)
            select new BrandColors(publication.PrimaryColor, publication.AccentColor))
            .SingleOrDefaultAsync(cancellationToken);

        return colors is not null && BrandColorRules.IsReadable(colors) ? colors : null;
    }
}
