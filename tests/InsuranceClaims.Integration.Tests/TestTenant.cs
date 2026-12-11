using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Chooses the tenant for a context used directly by a test, without an HTTP request.</summary>
internal sealed class TestTenant : ICurrentTenant
{
    public TenantContext? Context { get; private set; }

    internal static TestTenant For(Guid tenantId)
    {
        TestTenant tenant = new();
        tenant.Use(tenantId);
        return tenant;
    }

    internal void Use(Guid tenantId) =>
        Context = new TenantContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), tenantId);
}
