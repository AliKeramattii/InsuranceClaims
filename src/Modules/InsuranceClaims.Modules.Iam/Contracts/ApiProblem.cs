using System.Diagnostics;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// The only error body of the API (docs/21-API_AUDIT_ARCHITECTURE.md): application/problem+json with
/// type, title, status, a stable code and the trace identifier. It takes no exception and no free
/// text, so nothing internal can reach it. Every refusal, in every module and in the host, is made here.
/// </summary>
public sealed class ApiProblem : IResult
{
    public const string ContentType = "application/problem+json";

    private const string TypePrefix = "urn:insuranceclaims:problem:";

    private readonly string code;
    private readonly IReadOnlyDictionary<string, string[]>? errors;
    private readonly IReadOnlyList<StaffMembership>? memberships;

    /// <param name="status">The HTTP status.</param>
    /// <param name="code">A stable machine-readable code; the usual one for the status if omitted.</param>
    public ApiProblem(int status, string? code = null)
    {
        Status = status;
        this.code = code ?? CodeFor(status);
    }

    private ApiProblem(
        int status,
        string code,
        IReadOnlyDictionary<string, string[]>? errors,
        IReadOnlyList<StaffMembership>? memberships)
        : this(status, code)
    {
        this.errors = errors;
        this.memberships = memberships;
    }

    public int Status { get; }

    /// <summary>How long the caller has to wait, sent as Retry-After in whole seconds.</summary>
    public TimeSpan? RetryAfter { get; init; }

    /// <summary>400 naming the fields at fault. The messages state the rule, never the value sent.</summary>
    public static ApiProblem InvalidFields(IReadOnlyDictionary<string, string[]> errors) =>
        new(StatusCodes.Status400BadRequest, "invalid_request", errors, null);

    /// <summary>409 listing the memberships the caller, already authenticated by password, may choose.</summary>
    public static ApiProblem MembershipSelectionRequired(IReadOnlyList<StaffMembership> memberships) =>
        new(StatusCodes.Status409Conflict, "membership_selection_required", null, memberships);

    public Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        Dictionary<string, object?> body = new()
        {
            ["type"] = TypePrefix + code,
            ["title"] = ReasonPhrases.GetReasonPhrase(Status),
            ["status"] = Status,
            ["code"] = code,
            ["traceId"] = RequestCorrelation.Of(httpContext),
        };
        if (errors is not null)
        {
            body["errors"] = errors;
        }

        if (memberships is not null)
        {
            body["memberships"] = memberships
                .Select(x => new { x.MembershipId, x.OrganizationName })
                .ToArray();
        }

        httpContext.Response.StatusCode = Status;
        httpContext.Response.Headers.CacheControl = "no-store";
        if (RetryAfter is { } wait)
        {
            httpContext.Response.Headers.RetryAfter =
                Math.Max(1, (long)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        return httpContext.Response.WriteAsJsonAsync(
            body, options: null, contentType: ContentType, httpContext.RequestAborted);
    }

    private static string CodeFor(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "invalid_request",
        StatusCodes.Status401Unauthorized => "authentication_required",
        StatusCodes.Status403Forbidden => "access_denied",
        StatusCodes.Status404NotFound => "resource_unavailable",
        StatusCodes.Status405MethodNotAllowed => "method_not_allowed",
        StatusCodes.Status409Conflict => "state_conflict",
        StatusCodes.Status412PreconditionFailed => "stale_version",
        StatusCodes.Status413PayloadTooLarge => "payload_limit",
        StatusCodes.Status415UnsupportedMediaType => "unsupported_media",
        StatusCodes.Status428PreconditionRequired => "precondition_required",
        StatusCodes.Status429TooManyRequests => "rate_limited",
        StatusCodes.Status503ServiceUnavailable => "dependency_unavailable",
        >= 500 => "unexpected_failure",
        _ => "request_rejected",
    };
}

/// <summary>
/// The identifier that ties an error answer to the server's logs and audit records of the same request.
/// </summary>
public static class RequestCorrelation
{
    public static string Of(HttpContext? httpContext) =>
        Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity
            ? activity.TraceId.ToHexString()
            : httpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
}
