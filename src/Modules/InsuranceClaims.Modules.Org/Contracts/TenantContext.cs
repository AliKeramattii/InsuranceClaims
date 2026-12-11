namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>The brokerage tenant a request acts in, as established by the backend.</summary>
public sealed record TenantContext(Guid AccountId, Guid MembershipId, Guid OrganizationId, Guid TenantId);

/// <summary>
/// Owners of tenant data read the scope from here. A null context means no tenant data may be
/// read or written.
/// </summary>
public interface ICurrentTenant
{
    TenantContext? Context { get; }
}
