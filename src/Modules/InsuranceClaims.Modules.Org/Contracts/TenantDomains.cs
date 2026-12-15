namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>A public destination selected by domain. It carries no membership or permission.</summary>
public sealed record TenantDomainDestination(Guid TenantId, Guid OrganizationId, string DisplayName);

public interface ITenantDomainDirectory
{
    Task<TenantDomainDestination?> ResolveAsync(string hostname, CancellationToken cancellationToken, bool includeSuspended = false);
    Task<TenantDomainDestination?> ResolveOrganizationAsync(Guid organizationId, CancellationToken cancellationToken,
        bool includeSuspended = false);
}

/// <summary>Recognizes names reserved by the current host routing configuration.</summary>
public interface ITenantDomainReservations
{
    bool IsReserved(string canonicalHostname);
}

/// <summary>Used by authorized server deployment, outside the tenant HTTP API.</summary>
public interface ITenantDomainDeployment
{
    Task<TenantDomainRegistration?> InspectAsync(Guid tenantId, string hostname, CancellationToken token);
    Task<TenantDomainRegistration?> RegisterAsync(Guid tenantId, string hostname, string operatorId, CancellationToken token);
    Task<TenantDomainRegistration?> ActivateAsync(Guid tenantId, string hostname, string approvedVersion,
        Guid approvalId, string operatorId, CancellationToken token);
}

public sealed record TenantDomainRegistration(Guid DomainId, string Hostname, bool IsActive, string Version);
