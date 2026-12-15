using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal sealed class TenantDomainDirectory(IConfiguration configuration, IServiceProvider services) : ITenantDomainDirectory
{
    public Task<TenantDomainDestination?> ResolveAsync(string hostname, CancellationToken cancellationToken,
        bool includeSuspended = false)
    {
        if (TenantHostname.Normalize(hostname) is not string canonical || !canonical.Contains('.')
            || string.IsNullOrWhiteSpace(configuration.GetConnectionString(ModulePersistence.ConnectionStringName)))
        {
            return Task.FromResult<TenantDomainDestination?>(null);
        }

        OrgDbContext database = services.GetRequiredService<OrgDbContext>();
        return (
            from domain in database.TenantDomains
            join tenant in database.BrokerageTenants on domain.TenantId equals tenant.TenantId
            join organization in database.Organizations on tenant.OrganizationId equals organization.OrganizationId
            where domain.Hostname == canonical && domain.IsActive
                && (organization.AccessState == "Active" || (includeSuspended && organization.AccessState == "Suspended"))
            select new TenantDomainDestination(tenant.TenantId, organization.OrganizationId, organization.DisplayName))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public Task<TenantDomainDestination?> ResolveOrganizationAsync(Guid organizationId, CancellationToken cancellationToken,
        bool includeSuspended = false)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString(ModulePersistence.ConnectionStringName)))
        {
            return Task.FromResult<TenantDomainDestination?>(null);
        }

        OrgDbContext database = services.GetRequiredService<OrgDbContext>();
        return (
            from tenant in database.BrokerageTenants
            join organization in database.Organizations on tenant.OrganizationId equals organization.OrganizationId
            where organization.OrganizationId == organizationId
                && (organization.AccessState == "Active" || (includeSuspended && organization.AccessState == "Suspended"))
            select new TenantDomainDestination(tenant.TenantId, organization.OrganizationId, organization.DisplayName))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
