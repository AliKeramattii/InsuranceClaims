namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>A public destination selected by domain. It carries no membership or permission.</summary>
public sealed record TenantDomainDestination(Guid TenantId, Guid OrganizationId, string DisplayName);

public interface ITenantDomainDirectory
{
    Task<TenantDomainDestination?> ResolveAsync(string hostname, CancellationToken cancellationToken);
    Task<TenantDomainDestination?> ResolveOrganizationAsync(Guid organizationId, CancellationToken cancellationToken);
}

/// <summary>Recognizes names reserved by the current host routing configuration.</summary>
public interface ITenantDomainReservations
{
    bool IsReserved(string canonicalHostname);
}
