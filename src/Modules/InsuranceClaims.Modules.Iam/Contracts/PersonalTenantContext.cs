using System.Security.Cryptography;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>A destination verified by the host. It grants no membership or permission.</summary>
public sealed record PersonalTenantContext(Guid TenantId, Guid OrganizationId, string DisplayName, bool PathScoped = false)
{
    public string CookieSuffix => Convert.ToHexString(SHA256.HashData(TenantId.ToByteArray()).AsSpan(0, 16));
}
