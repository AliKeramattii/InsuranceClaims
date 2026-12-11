using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace InsuranceClaims.Shared.Persistence;

/// <summary>
/// Shared by the owners of tenant data. Reads are limited by a named query filter in each context;
/// the filter does not cover writes, so every save is checked here as well.
/// </summary>
internal static class TenantIsolation
{
    internal const string FilterName = "Tenant";
    private const string OwnerProperty = "OwnerTenantId";

    /// <summary>Refuses the whole save if any changed row is not owned by the current tenant.</summary>
    internal static void EnsureWritesStayInTenant(ChangeTracker changes, Guid? tenantId)
    {
        foreach (EntityEntry entry in changes.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)
                || entry.Metadata.FindProperty(OwnerProperty) is null)
            {
                continue;
            }

            PropertyEntry owner = entry.Property(OwnerProperty);
            if (tenantId is not Guid current
                || !current.Equals(owner.CurrentValue)
                || !current.Equals(owner.OriginalValue))
            {
                throw new InvalidOperationException(
                    $"Tenant isolation: a {entry.Metadata.ClrType.Name} outside the current tenant cannot be saved.");
            }
        }
    }
}
