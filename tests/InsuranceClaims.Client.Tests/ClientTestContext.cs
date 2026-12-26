using System.Net;
using System.Text;
using Bunit;
using Bunit.TestDoubles;
using InsuranceClaims.Client;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Client.Tests;

/// <summary>
/// The client's own services over a scripted server, so each answer the API can give is shown to the
/// component exactly as the contract writes it. The real server is exercised by the integration tests.
/// </summary>
public abstract class ClientTestContext : BunitContext
{
    protected ClientTestContext()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        // The framework's real authorization, replacing the test library's placeholder.
        ServiceCollection authorization = new();
        authorization.AddAuthorizationCore();
        foreach (ServiceDescriptor service in authorization)
        {
            Services.Add(service);
        }

        Services.AddSingleton(new HttpClient(Server) { BaseAddress = new Uri("https://localhost/") });
        Services.AddInsuranceClaimsClient();
    }

    private protected ScriptedServer Server { get; } = new();

    protected BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    protected string Path => new Uri(Navigation.Uri).PathAndQuery;
}

internal sealed record Sent(
    HttpMethod Method, string Path, string? CsrfToken, string Body, string? IdempotencyKey = null,
    string? IfMatch = null, string? Query = null);

internal sealed class ScriptedServer : HttpMessageHandler
{
    private const string Session = "/api/auth/session";

    private readonly Dictionary<string, Queue<Func<HttpResponseMessage>>> answers = [];

    internal List<Sent> Requests { get; } = [];

    internal bool SignedIn { get; set; }

    internal bool Unreachable { get; set; }

    internal bool CanReadCaseNav { get; set; } = true;
    internal bool CanReadMemberNav { get; set; } = true;
    internal bool CanReadAssessmentNav { get; set; }
    internal bool CanReadReferralNav { get; set; }
    internal bool CanReadInboxNav { get; set; } = true;

    /// <summary>Registered cases whose first review is open: the dashboard's own question, beside the summary.</summary>
    internal int Unreviewed { get; set; }

    internal Task? WaitForPostResponse { get; set; }
    internal Task? WaitForCaseListResponse { get; set; }

    /// <summary>The brand object of the session answer, as JSON; none when null.</summary>
    internal string? SessionBrand { get; set; }

    /// <summary>Asked by the form itself. Without a scripted question the server has none, as with the Dev stand-in.</summary>
    internal List<Sent> CaptchaRequests { get; } = [];

    internal IEnumerable<Sent> Posts => Requests.Where(x => x.Method == HttpMethod.Post);

    internal void Answer(string path, HttpStatusCode status, string? problemOrJson = null, bool signsIn = false, string? eTag = null,
        TimeSpan? retryAfter = null)
    {
        if (!answers.TryGetValue(path, out Queue<Func<HttpResponseMessage>>? queue))
        {
            answers[path] = queue = new();
        }

        queue.Enqueue(() =>
        {
            SignedIn |= signsIn;
            HttpResponseMessage response = Response(status, problemOrJson);
            if (eTag is not null)
            {
                response.Headers.TryAddWithoutValidation("ETag", eTag);
            }

            if (retryAfter is { } wait)
            {
                response.Headers.RetryAfter = new(wait);
            }

            return response;
        });
    }

    internal static string Problem(int status, string code) =>
        $$"""{"type":"urn:insuranceclaims:problem:{{code}}","title":"Synthetic title","status":{{status}},"code":"{{code}}","traceId":"synthetic-trace-1"}""";

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.AbsolutePath;
        if (request.Method == HttpMethod.Get)
        {
            if ((path == "/api/cases/registration-options" || path.EndsWith("/registrations/options", StringComparison.Ordinal))
                && !answers.ContainsKey(path))
                return Response(HttpStatusCode.OK, """{"accidentKinds":["TwoVehicle","SingleVehicle","Pedestrian","FixedObject","ThirdPartyProperty"],"lossKinds":["Financial","Bodily","Both"]}""");
            bool? allowed = (path, request.RequestUri.Query) switch
            {
                ("/api/cases", "?limit=1") => CanReadCaseNav,
                ("/api/members", "?pageSize=1") => CanReadMemberNav,
                ("/api/assignments/mine", "?limit=1") => CanReadAssessmentNav,
                ("/api/insurer/claim-referrals", "?limit=1") => CanReadReferralNav,
                ("/api/notifications/unread-count", "") when !answers.ContainsKey(path) => CanReadInboxNav,
                _ => null,
            };
            if (path == "/api/cases/summary" && request.RequestUri.Query == "?state=Open&reviewReadiness=NotConfirmed" && SignedIn)
            {
                return Response(HttpStatusCode.OK, $$"""{"total":{{Unreviewed}},"byState":[{"state":"Open","count":{{Unreviewed}}}]}""");
            }

            if (allowed is bool capability)
            {
                return Response(!SignedIn ? HttpStatusCode.Unauthorized
                    : capability ? HttpStatusCode.OK : HttpStatusCode.Forbidden,
                    capability && path == "/api/notifications/unread-count" ? """{"unreadCount":0}""" : null);
            }
        }

        bool captcha = path == "/api/auth/staff/captcha";
        (captcha ? CaptchaRequests : Requests).Add(new Sent(
            request.Method,
            path,
            request.Headers.TryGetValues("X-CSRF-TOKEN", out IEnumerable<string>? values) ? values.Single() : null,
            request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken),
            request.Headers.TryGetValues("Idempotency-Key", out IEnumerable<string>? keys) ? keys.Single() : null,
            request.Headers.TryGetValues("If-Match", out IEnumerable<string>? match) ? match.Single() : null,
            request.RequestUri.Query));

        if (Unreachable)
        {
            throw new HttpRequestException("Synthetic network failure with internal detail");
        }

        if (captcha && !(answers.TryGetValue(path, out var questions) && questions.Count > 0))
        {
            return Response(HttpStatusCode.NoContent, null);
        }

        if (request.Method == HttpMethod.Post && WaitForPostResponse is { } pending)
        {
            await pending.WaitAsync(cancellationToken);
        }

        if (request.Method == HttpMethod.Get && path == "/api/cases" && WaitForCaseListResponse is { } listResponse)
        {
            await listResponse.WaitAsync(cancellationToken);
        }

        if (path == "/api/auth/antiforgery")
        {
            return Response(HttpStatusCode.OK, """{"token":"synthetic-csrf","headerName":"X-CSRF-TOKEN"}""");
        }

        if (path == Session)
        {
            if (answers.TryGetValue(path, out Queue<Func<HttpResponseMessage>>? queue) && queue.TryDequeue(out var answer))
            {
                return answer();
            }

            return SignedIn
                ? Response(
                    HttpStatusCode.OK,
                    $$"""{"authLevel":"Mfa","organizationName":"Synthetic brokerage","brand":{{SessionBrand ?? "null"}}}""")
                : Response(HttpStatusCode.Unauthorized, Problem(401, "authentication_required"));
        }

        return answers[path].Dequeue()();
    }

    private static HttpResponseMessage Response(HttpStatusCode status, string? body)
    {
        HttpResponseMessage response = new(status);
        if (body is not null)
        {
            response.Content = new StringContent(
                body,
                Encoding.UTF8,
                (int)status >= 400 && body.StartsWith('{') ? "application/problem+json" : "application/json");
        }

        return response;
    }
}
