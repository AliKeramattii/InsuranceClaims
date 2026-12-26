using System.Security.Claims;
using System.Text.Json.Serialization;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Iam.Api;

/// <summary>Contract: wwwroot/openapi/auth.json in the host.</summary>
internal static class AuthEndpoints
{
    internal const string ChallengeCookie = "__Host-ic_signin";
    internal const string PersonalChallengeCookie = "__Host-ic_personal_signin";

    internal static void Map(IEndpointRouteBuilder app)
    {
        RouteGroupBuilder auth = app.MapGroup("/api/auth");
        auth.MapGet("antiforgery", GetAntiforgeryToken)
            .WithName("GetAntiforgeryToken")
            .AllowAnonymous();
        auth.MapPost("staff/captcha", CreateCaptcha)
            .WithName("CreateCaptcha")
            .AllowAnonymous()
            .RequireRateLimiting(AuthenticationPolicy.CaptchaRateLimitPolicy);
        auth.MapPost("staff/sign-in", StartStaffSignInAsync)
            .WithName("StartStaffSignIn")
            .AllowAnonymous()
            .RequireRateLimiting(AuthenticationPolicy.RateLimitPolicy);
        auth.MapPost("staff/otp", CompleteStaffSignInAsync)
            .WithName("CompleteStaffSignIn")
            .AllowAnonymous()
            .RequireRateLimiting(AuthenticationPolicy.RateLimitPolicy);
        auth.MapPost("staff/resend", ResendStaffCodeAsync)
            .WithName("ResendStaffCode")
            .AllowAnonymous()
            .RequireRateLimiting(AuthenticationPolicy.RateLimitPolicy);
        auth.MapPost("staff/password", ReplaceTemporaryPasswordAsync)
            .WithName("ReplaceTemporaryPassword")
            .AllowAnonymous()
            .RequireRateLimiting(AuthenticationPolicy.RateLimitPolicy);
        auth.MapPost("personal/sign-in", StartPersonalSignInAsync)
            .WithName("StartPersonalSignIn")
            .AllowAnonymous()
            .RequireRateLimiting(AuthenticationPolicy.RateLimitPolicy);
        auth.MapPost("personal/otp", CompletePersonalSignInAsync)
            .WithName("CompletePersonalSignIn")
            .AllowAnonymous()
            .RequireRateLimiting(AuthenticationPolicy.RateLimitPolicy);
        auth.MapGet("session", GetSessionAsync)
            .WithName("GetSession")
            .RequireAuthorization(AccessPolicies.SignedIn)
            .WithMetadata(new RequiresSessionMetadata());
        auth.MapPost("sign-out", SignOutAsync)
            .WithName("SignOut")
            .RequireAuthorization(AccessPolicies.SignedIn)
            .WithMetadata(new RequiresSessionMetadata());
        auth.MapPost("sign-out-all", SignOutAllAsync)
            .WithName("SignOutAll")
            .RequireAuthorization(AccessPolicies.SignedIn)
            .WithMetadata(new RequiresSessionMetadata());
        auth.MapPost("fresh-action", StartFreshActionAsync)
            .WithName("StartFreshAction")
            .RequireAuthorization(AccessPolicies.SignedIn)
            .WithMetadata(new RequiresSessionMetadata())
            .RequireRateLimiting(AuthenticationPolicy.RateLimitPolicy);
    }

    /// <summary>The token belongs to the current identity: fetch a new one after signing in or out.</summary>
    private static IResult GetAntiforgeryToken(HttpContext http, IAntiforgery antiforgery)
    {
        AntiforgeryTokenSet tokens = antiforgery.GetAndStoreTokens(http);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new AntiforgeryTokenResponse(tokens.RequestToken!, tokens.HeaderName!));
    }

    /// <summary>A question of the built-in CAPTCHA. No content where another verifier is in use.</summary>
    private static IResult CreateCaptcha(CaptchaRequest request, HttpContext http, ICaptchaVerifier captcha)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (!SumCaptcha.IsAction(request.Action))
        {
            return Problem(StatusCodes.Status400BadRequest, "invalid_request");
        }

        return captcha is SumCaptcha sum ? Results.Ok(sum.Issue(request.Action!)) : Results.NoContent();
    }

    /// <summary>
    /// What the interface needs to know about the caller's own session, and nothing it could act with:
    /// no identifier, role or permission. Refused when the session's membership is no longer active.
    /// </summary>
    private static async Task<IResult> GetSessionAsync(HttpContext http, CancellationToken cancellationToken)
    {
        if (CurrentSessionId(http) is null
            || !Guid.TryParse(http.User.FindFirstValue(SessionClaimTypes.AccountId), out Guid accountId))
        {
            return Problem(StatusCodes.Status401Unauthorized, "authentication_required");
        }

        StaffMembership? membership = null;
        TenantRequestContext? destination = http.Features.Get<TenantRequestContext>();
        if (Guid.TryParse(http.User.FindFirstValue(SessionClaimTypes.MembershipId), out Guid membershipId))
        {
            // Resolved only now: a parameter would create data services for an anonymous caller too.
            IReadOnlyList<StaffMembership> memberships = await http.RequestServices
                .GetRequiredService<IStaffMembershipDirectory>()
                .FindActiveAsync(accountId, cancellationToken, destination?.OrganizationId);
            membership = memberships.SingleOrDefault(x => x.MembershipId == membershipId);
            if (membership is null)
            {
                return Problem(StatusCodes.Status403Forbidden, "access_denied");
            }
        }

        http.Response.Headers.CacheControl = "no-store";
        IOrganizationBrandSource brands = http.RequestServices.GetRequiredService<IOrganizationBrandSource>();
        OrganizationBrand brand = destination is not null
            ? await brands.ForTenantAsync(destination, cancellationToken)
            : await brands.ForAsync(membership?.OrganizationId, cancellationToken);
        return Results.Ok(new SessionResponse(
            http.User.FindFirstValue(SessionClaimTypes.AuthLevel)!,
            membership?.OrganizationName,
            brand));
    }

    private static async Task<IResult> StartStaffSignInAsync(
        StaffSignInRequest request,
        HttpContext http,
        StaffSignIn signIn,
        SessionService sessions,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (request.LoginIdentifier is not { Length: > 0 and <= AuthenticationPolicy.MaxLoginIdentifierLength }
            || request.Password is not { Length: > 0 and <= AuthenticationPolicy.MaxPasswordLength }
            || request.CaptchaResponse is not { Length: > 0 and <= 4096 }
            || (request.Platform && (request.MembershipId.HasValue || http.Features.Get<TenantRequestContext>() is not null)))
        {
            return Problem(StatusCodes.Status400BadRequest, "invalid_request");
        }

        SignInStart start = await signIn.StartAsync(
            request.LoginIdentifier, request.Password, request.CaptchaResponse, request.MembershipId,
            http.Features.Get<TenantRequestContext>(), cancellationToken, request.Platform);

        switch (start.Outcome)
        {
            case SignInOutcome.SignedIn:
                return await BeginSessionAsync(http, sessions, start.Staff!, AuthLevels.Password, cancellationToken)
                    ? Results.NoContent() : Problem(StatusCodes.Status401Unauthorized, "invalid_credentials");
            case SignInOutcome.CaptchaRejected:
                return Problem(StatusCodes.Status400BadRequest, "captcha_rejected");
            case SignInOutcome.InvalidCredentials:
                return Problem(StatusCodes.Status401Unauthorized, "invalid_credentials");
            case SignInOutcome.MembershipSelectionRequired:
                return ApiProblem.MembershipSelectionRequired(start.Memberships!);
            default:
                return StaffCodeAnswer(http, start);
        }
    }

    /// <summary>
    /// Another code for the sign-in the cookie names. One refusal stands for a missing, foreign, used or
    /// expired cookie, an account that may no longer sign in and the limit of codes: the password is needed.
    /// </summary>
    private static async Task<IResult> ResendStaffCodeAsync(
        HttpContext http, StaffSignIn signIn, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        return PendingChallenge.Parse(http.Request.Cookies[ChallengeCookie]) is { ProvedAt: not null } pending
            ? StaffCodeAnswer(http, await signIn.ResendAsync(pending, http.Features.Get<TenantRequestContext>(), cancellationToken))
            : Problem(StatusCodes.Status401Unauthorized, "password_required");
    }

    private static IResult StaffCodeAnswer(HttpContext http, SignInStart start)
    {
        switch (start.Outcome)
        {
            case SignInOutcome.CodeSent:
            case SignInOutcome.PasswordChangeCodeSent:
                http.Response.Cookies.Append(
                    ChallengeCookie, start.Challenge!.Serialize(), ChallengeCookieOptions());
                return Results.Json(
                    new CodeSentResponse(start.Challenge.ExpiresAt, start.Outcome == SignInOutcome.PasswordChangeCodeSent,
                        start.ResendAt, start.MaskedPhone),
                    statusCode: StatusCodes.Status202Accepted);
            case SignInOutcome.PasswordRequired:
                return Problem(StatusCodes.Status401Unauthorized, "password_required");
            case SignInOutcome.CodeRequestedTooSoon:
                return TooSoon(start);
            case SignInOutcome.TemporarilyLocked:
                return Problem(StatusCodes.Status429TooManyRequests, "otp_temporarily_locked");
            default:
                return Problem(StatusCodes.Status503ServiceUnavailable, "authentication_unavailable");
        }
    }

    /// <summary>The only refusal that says how long to wait: a lock after wrong codes does not.</summary>
    private static ApiProblem TooSoon(SignInStart start) =>
        new(StatusCodes.Status429TooManyRequests, "otp_requested_too_soon") { RetryAfter = start.RetryAfter };

    private static async Task<IResult> CompleteStaffSignInAsync(
        OtpRequest request,
        HttpContext http,
        StaffSignIn signIn,
        SessionService sessions,
        CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        PendingChallenge? pending = PendingChallenge.Parse(http.Request.Cookies[ChallengeCookie]);
        if (pending is null || request.Code is not string code || !OtpCodes.IsWellFormed(code))
        {
            return Problem(StatusCodes.Status401Unauthorized, "otp_rejected");
        }

        VerifiedStaff? staff = await signIn.CompleteAsync(
            pending, code, http.Features.Get<TenantRequestContext>(), cancellationToken);
        if (staff is null)
        {
            return Problem(StatusCodes.Status401Unauthorized, "otp_rejected");
        }

        return await BeginSessionAsync(http, sessions, staff, AuthLevels.Mfa, cancellationToken)
            ? Results.NoContent() : Problem(StatusCodes.Status401Unauthorized, "otp_rejected");
    }

    /// <summary>The second step for a temporary password. It ends without a session.</summary>
    private static async Task<IResult> ReplaceTemporaryPasswordAsync(
        ReplaceTemporaryPasswordRequest request, HttpContext http, StaffSignIn signIn, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (request.NewPassword is not
            { Length: >= AuthenticationPolicy.MinNewPasswordLength and <= AuthenticationPolicy.MaxPasswordLength } password)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["newPassword"] =
                    [$"Must be {AuthenticationPolicy.MinNewPasswordLength} to {AuthenticationPolicy.MaxPasswordLength} characters."],
            });
        }

        if (PendingChallenge.Parse(http.Request.Cookies[ChallengeCookie]) is not { } pending
            || request.Code is not string code || !OtpCodes.IsWellFormed(code))
        {
            return Problem(StatusCodes.Status401Unauthorized, "otp_rejected");
        }

        switch (await signIn.ChangeTemporaryPasswordAsync(pending, code, password, cancellationToken))
        {
            case PasswordChange.Changed:
                http.Response.Cookies.Delete(ChallengeCookie, ChallengeCookieOptions());
                return Results.NoContent();
            case PasswordChange.SamePassword:
                return Problem(StatusCodes.Status400BadRequest, "password_unchanged");
            default:
                return Problem(StatusCodes.Status401Unauthorized, "otp_rejected");
        }
    }

    private static async Task<IResult> StartPersonalSignInAsync(
        PersonalSignInRequest request, HttpContext http, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (http.Features.Get<TenantRequestContext>() is not { } tenant)
        {
            return Problem(StatusCodes.Status404NotFound, "tenant_host_unavailable");
        }
        if (PersonalSignIn.NormalizeMobile(request.Mobile) is not string mobile)
        {
            return Problem(StatusCodes.Status400BadRequest, "invalid_request");
        }
        PersonalSignIn signIn = http.RequestServices.GetRequiredService<PersonalSignIn>();
        if (!signIn.IsConfigured)
        {
            return Problem(StatusCodes.Status503ServiceUnavailable, "authentication_unavailable");
        }

        SignInStart start = await signIn.StartAsync(tenant, mobile, cancellationToken);
        switch (start.Outcome)
        {
            case SignInOutcome.CodeSent:
                PendingChallenge pending = start.Challenge!;
                http.Response.Cookies.Append(PersonalChallengeName(tenant), pending.Serialize(), ChallengeCookieOptions());
                return Results.Json(new CodeSentResponse(pending.ExpiresAt, ResendAt: start.ResendAt), statusCode: StatusCodes.Status202Accepted);
            case SignInOutcome.CodeRequestedTooSoon:
                return TooSoon(start);
            case SignInOutcome.TemporarilyLocked:
                return Problem(StatusCodes.Status429TooManyRequests, "otp_temporarily_locked");
            default:
                return Problem(StatusCodes.Status503ServiceUnavailable, "authentication_unavailable");
        }
    }

    private static async Task<IResult> CompletePersonalSignInAsync(
        PersonalOtpRequest request, HttpContext http, CancellationToken cancellationToken)
    {
        http.Response.Headers.CacheControl = "no-store";
        if (http.Features.Get<TenantRequestContext>() is not { } tenant)
        {
            return Problem(StatusCodes.Status404NotFound, "tenant_host_unavailable");
        }

        string challengeCookie = PersonalChallengeName(tenant);
        PendingChallenge? pending = PendingChallenge.Parse(http.Request.Cookies[challengeCookie]);
        if (pending is null || pending.MembershipId != Guid.Empty || request.Code is not string code
            || !OtpCodes.IsWellFormed(code) || PersonalSignIn.NormalizeMobile(request.Mobile) is not string mobile)
        {
            return Problem(StatusCodes.Status401Unauthorized, "otp_rejected");
        }
        PersonalSignIn signIn = http.RequestServices.GetRequiredService<PersonalSignIn>();
        if (!signIn.IsConfigured)
        {
            return Problem(StatusCodes.Status503ServiceUnavailable, "authentication_unavailable");
        }
        string? reference = await signIn.CompleteAsync(tenant, pending, mobile, code, CurrentSessionId(http), cancellationToken);
        if (reference is null)
        {
            return Problem(StatusCodes.Status401Unauthorized, "otp_rejected");
        }

        await http.SignInAsync(SessionCookie.PersonalScheme, SessionCookie.TicketFor(reference));
        http.Response.Cookies.Delete(challengeCookie, ChallengeCookieOptions());
        return Results.NoContent();
    }

    internal static string PersonalChallengeName(TenantRequestContext tenant) =>
        $"{PersonalChallengeCookie}_{tenant.CookieSuffix}";

    /// <summary>Signing in always makes a new session; one this browser already held is closed.</summary>
    private static async Task<bool> BeginSessionAsync(
        HttpContext http,
        SessionService sessions,
        VerifiedStaff staff,
        string authLevel,
        CancellationToken cancellationToken)
    {
        string? reference = await sessions.IssueAsync(
            staff.AccountId, staff.Membership?.MembershipId, staff.Membership?.OrganizationId, authLevel,
            staff.VerifiedAt, cancellationToken, http.Features.Get<TenantRequestContext>(), CurrentSessionId(http), staff.PlatformGrantId);
        if (reference is null)
        {
            return false;
        }
        await http.SignInAsync(SessionCookie.Scheme, SessionCookie.TicketFor(reference));
        http.Response.Cookies.Delete(ChallengeCookie, ChallengeCookieOptions());
        return true;
    }

    private static async Task<IResult> SignOutAsync(HttpContext http, CancellationToken cancellationToken)
    {
        if (CurrentSessionId(http) is not Guid sessionId)
        {
            return Problem(StatusCodes.Status401Unauthorized, "authentication_required");
        }

        // Resolved only now: a parameter would create data services for an anonymous caller too.
        await http.RequestServices.GetRequiredService<SessionService>()
            .CloseAsync(sessionId, "Revoked", "SignOut", cancellationToken);
        await http.SignOutAsync(SessionCookie.SelectScheme(http));
        return Results.NoContent();
    }

    private static Guid? CurrentSessionId(HttpContext http) =>
        Guid.TryParse(http.User.FindFirstValue(SessionClaimTypes.SessionId), out Guid id) ? id : null;

    private static async Task<IResult> SignOutAllAsync(HttpContext http, CancellationToken cancellationToken)
    {
        if (CurrentSessionId(http) is not Guid sessionId
            || !Guid.TryParse(http.User.FindFirstValue(SessionClaimTypes.AccountId), out Guid accountId))
        {
            return Problem(StatusCodes.Status401Unauthorized, "authentication_required");
        }

        bool personal = http.User.Identity?.AuthenticationType == SessionCookie.PersonalScheme;
        await http.RequestServices.GetRequiredService<SessionService>()
            .CloseAllAsync(accountId, sessionId, personal, http.Features.Get<TenantRequestContext>(), cancellationToken);
        await http.SignOutAsync(SessionCookie.SelectScheme(http));
        return Results.NoContent();
    }

    private static async Task<IResult> StartFreshActionAsync(FreshActionInput body, HttpContext http,
        FreshActionMfa fresh, CancellationToken cancellationToken)
    {
        Guid? resourceId = FreshActionMfa.ResourceParameter(body.Operation) switch
        {
            "caseId" => body.CaseId,
            "referralId" => body.ReferralId,
            "requestId" => body.RequestId,
            "relationshipId" => body.RelationshipId,
            "discrepancyId" => body.DiscrepancyId,
            "paymentId" => body.PaymentId,
            "organizationId" => body.OrganizationId,
            "delegationId" => body.DelegationId,
            "membershipId" => body.MembershipId,
            _ => null,
        };
        bool platformDelegation = DelegationActions.IsPlatform(body.Operation);
        Guid? organizationScope = platformDelegation ? body.OrganizationId : null;
        Guid?[] specifiedTargets =
        [
            body.CaseId, body.ReferralId, body.RequestId, body.RelationshipId, body.DiscrepancyId, body.PaymentId,
            platformDelegation ? null : body.OrganizationId, body.DelegationId, body.MembershipId,
        ];
        if (resourceId is not { } target || (target == Guid.Empty && !PlatformFeatureActions.IsAction(body.Operation)
                && !PlatformOrganizationAccess.IsCatalogPublication(body.Operation))
            || (target != Guid.Empty && PlatformOrganizationAccess.IsCatalogPublication(body.Operation))
            || !FreshActionMfa.IsVersionTag(body.Version, body.Operation)
            || (platformDelegation && (organizationScope is null || organizationScope == Guid.Empty))
            || specifiedTargets.Count(id => id.HasValue) != 1 || body.CaptchaResponse is not { Length: > 0 and <= 4096 })
        {
            return Problem(StatusCodes.Status400BadRequest, "invalid_request");
        }

        if (body.OrganizationId.HasValue && !PlatformOrganizationAccess.IsAllowed(http.User, http))
        {
            return Problem(StatusCodes.Status403Forbidden, "access_denied");
        }

        SignInStart started = await fresh.StartAsync(http.User, body.Operation!, target, body.Version!,
            body.CaptchaResponse, cancellationToken, organizationScope);
        http.Response.Headers.CacheControl = "no-store";
        switch (started.Outcome)
        {
            case SignInOutcome.CodeSent:
                PendingChallenge challenge = started.Challenge!;
                http.Response.Cookies.Append(FreshActionMfa.Cookie, challenge.Serialize(), ChallengeCookieOptions());
                return Results.Json(new CodeSentResponse(challenge.ExpiresAt), statusCode: StatusCodes.Status202Accepted);
            case SignInOutcome.CaptchaRejected:
                return Problem(StatusCodes.Status400BadRequest, "captcha_rejected");
            case SignInOutcome.CodeRequestedTooSoon:
            case SignInOutcome.TemporarilyLocked:
                return Problem(StatusCodes.Status429TooManyRequests, "otp_temporarily_unavailable");
            case SignInOutcome.InvalidCredentials:
                return Problem(StatusCodes.Status403Forbidden, "fresh_authentication_unavailable");
            default:
                return Problem(StatusCodes.Status503ServiceUnavailable, "authentication_unavailable");
        }
    }

    private static CookieOptions ChallengeCookieOptions() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/",
        IsEssential = true,
        MaxAge = AuthenticationPolicy.OtpLifetime,
    };

    private static ApiProblem Problem(int status, string code) => new(status, code);
}

/// <param name="Action">What the answer will be good for: signin or fresh.</param>
internal sealed record CaptchaRequest(string? Action);

internal sealed record AntiforgeryTokenResponse(string Token, string HeaderName);

/// <param name="PasswordChangeRequired">
/// Present only when the password was temporary: the code then goes to staff/password, not to staff/otp.
/// </param>
/// <param name="ResendAt">When another code may be asked for; absent when that first needs the password.</param>
/// <param name="MaskedPhone">Only for staff, after a correct password.</param>
internal sealed record CodeSentResponse(
    DateTimeOffset ExpiresAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool PasswordChangeRequired = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ResendAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MaskedPhone = null);

internal sealed record FreshActionInput(string? Operation, Guid? CaseId, Guid? ReferralId, Guid? RequestId, Guid? RelationshipId,
    Guid? DiscrepancyId, Guid? PaymentId, string? Version, string? CaptchaResponse, Guid? OrganizationId = null,
    Guid? DelegationId = null, Guid? MembershipId = null);

internal sealed record SessionResponse(string AuthLevel, string? OrganizationName, OrganizationBrand Brand);

/// <summary>A class, so that formatting it cannot print the password.</summary>
internal sealed class StaffSignInRequest
{
    public string? LoginIdentifier { get; init; }

    public string? Password { get; init; }

    public string? CaptchaResponse { get; init; }

    /// <summary>Needed only when the account has more than one active membership.</summary>
    public Guid? MembershipId { get; init; }

    /// <summary>Selects a separate MFA session for an existing platform grant on the shared host.</summary>
    public bool Platform { get; init; }
}

internal sealed class OtpRequest
{
    public string? Code { get; init; }
}

internal sealed class ReplaceTemporaryPasswordRequest
{
    public string? Code { get; init; }

    public string? NewPassword { get; init; }
}

internal sealed class PersonalSignInRequest
{
    public string? Mobile { get; init; }
}

internal sealed class PersonalOtpRequest
{
    public string? Mobile { get; init; }
    public string? Code { get; init; }
}
