using Microsoft.AspNetCore.Http;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>Validates an action-bound MFA proof for the current authenticated session.</summary>
public interface IFreshMfaEvidence
{
    Task<bool> IsValidAsync(HttpContext request, string operationCode, CancellationToken cancellationToken);
}
