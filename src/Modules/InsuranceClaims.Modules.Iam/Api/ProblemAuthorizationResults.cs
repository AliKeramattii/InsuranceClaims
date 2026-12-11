using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;

namespace InsuranceClaims.Modules.Iam.Api;

/// <summary>
/// Answers a refusal with a problem document: 401 without a session, otherwise 403 with the code the
/// failing requirement gave. Nothing about the resource is revealed.
/// </summary>
internal sealed class ProblemAuthorizationResults : IAuthorizationMiddlewareResultHandler
{
    public Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Succeeded)
        {
            return next(context);
        }

        (int status, string code) = authorizeResult.Challenged
            ? (StatusCodes.Status401Unauthorized, "authentication_required")
            : (StatusCodes.Status403Forbidden,
                authorizeResult.AuthorizationFailure?.FailureReasons.FirstOrDefault()?.Message ?? "access_denied");

        return new ApiProblem(status, code).ExecuteAsync(context);
    }
}
