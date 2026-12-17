using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.AspNetCore.Diagnostics;

namespace InsuranceClaims.Host.Security;

internal sealed partial class SafeApiExceptionHandler(ILogger<SafeApiExceptionHandler> logger)
{
    internal Task HandleAsync(HttpContext http)
    {
        Exception? error = http.Features.Get<IExceptionHandlerFeature>()?.Error;
        int status = error is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError;
        if (status >= StatusCodes.Status500InternalServerError)
        {
            LogFailure(logger, status, error?.GetType().Name ?? "Unknown", RequestCorrelation.Of(http));
        }

        return new ApiProblem(status).ExecuteAsync(http);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Request failed with {StatusCode} ({FailureType}), trace {TraceId}.")]
    private static partial void LogFailure(ILogger logger, int statusCode, string failureType, string traceId);
}
