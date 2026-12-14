using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Modules.Org.Persistence;

internal sealed class TenantDomain
{
    private TenantDomain() { }

    internal TenantDomain(string hostname, Guid tenantId, bool isActive)
    {
        if (TenantHostname.Normalize(hostname) is not string canonical || !canonical.Contains('.'))
        {
            throw new ArgumentException("A fully qualified DNS name is required.", nameof(hostname));
        }

        Hostname = canonical;
        TenantId = tenantId;
        IsActive = isActive;
    }

    public string Hostname { get; private set; } = null!;
    public Guid DomainId { get; private set; }
    public Guid TenantId { get; private set; }
    public bool IsActive { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    internal void Activate() => IsActive = true;
    internal void Deactivate() => IsActive = false;
}
