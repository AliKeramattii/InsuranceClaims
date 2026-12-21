using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using InsuranceClaims.Client.Auth;
using InsuranceClaims.Client.Cases;

namespace InsuranceClaims.Client.Review;

public sealed record CaseParty(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PartyId,
    string? FullName, string? Mobile, string? Side, [property: JsonRequired] IReadOnlyList<string> Roles, int? VehiclePosition);

public sealed record CasePolicy(
    string Side, string Coverage, string? InsurerName, string? PolicyNumber, DateOnly? ValidFrom, DateOnly? ValidTo);

public sealed record PartyList([property: JsonRequired] IReadOnlyList<CaseParty> Parties);
public sealed class GrantDecision(Guid partyId, bool revoke, Guid reference, string code)
{
    internal Guid? RepresentationRequestId { get; init; }
    internal Guid PartyId => partyId;
    internal bool Revoke => revoke;
    internal Guid Reference => reference;
    internal string Code => code;
}
public sealed record PolicyList([property: JsonRequired] IReadOnlyList<CasePolicy> Policies);

public sealed record DuplicateCandidate(
    Guid CaseId, string State, DateTimeOffset CreatedAt, DateTimeOffset? AccidentOccurredAt,
    [property: JsonRequired] IReadOnlyList<string> MatchedOn);

public sealed record DuplicateCandidateList([property: JsonRequired] IReadOnlyList<DuplicateCandidate> Items);

public sealed record CaseReview(
    Guid CaseId, string ReviewReadiness, DateTimeOffset? ConfirmedAt, Guid? ConfirmedByAccountId, string? Note,
    CaseReviewPermissions? Permissions = null);

public sealed record CaseReviewPermissions(
    bool UpdateDetails, bool ConfirmReview, bool ResolveDuplicate, bool ManageDocumentRequests,
    bool CorrectRegistration = false);

public sealed record DocumentRequestItemInput(string Description, string? Category, Guid? RecipientPartyId);
public sealed record DocumentRequestItem(Guid ItemId, string Description, string? Category, Guid? RecipientPartyId);

public sealed record CaseDocumentRequest(
    Guid RequestId, string State, DateTimeOffset CreatedAt, Guid? CreatedByAccountId,
    DateTimeOffset? CancelledAt, string? CancellationReason, [property: JsonRequired] IReadOnlyList<DocumentRequestItem> Items);

public sealed record DocumentRequestList([property: JsonRequired] IReadOnlyList<CaseDocumentRequest> Items);

/// <summary>Initial review operations from the cases OpenAPI contract.</summary>
public sealed class CaseReviewApi(HttpClient http, AuthApi auth)
{
    internal async Task<CaseResult<bool>> ChangeGrantAsync(Guid caseId, GrantDecision decision, string version, CancellationToken token)
    {
        string path = $"api/cases/{caseId}/parties/{decision.PartyId}/personal-grants";
        if (decision.RepresentationRequestId is Guid requestId)
            path = $"api/cases/{caseId}/parties/{decision.PartyId}/representations/{requestId}";
        else if (decision.Revoke) path += "/revoke";
        using var content = decision.RepresentationRequestId != null
            ? JsonContent.Create(new { decisionId = decision.Reference, revoke = decision.Revoke })
            : decision.Revoke
            ? JsonContent.Create(new { decisionReference = decision.Reference })
            : JsonContent.Create(new { evidenceId = decision.Reference });
        try
        {
            using var response = await auth.SendProtectedAsync(HttpMethod.Post, path, content,
                new CommandHeaders(Version: version, FreshCode: decision.Code).Apply, token);
            if (response.StatusCode != (decision.Revoke || decision.RepresentationRequestId != null ? HttpStatusCode.NoContent : HttpStatusCode.OK))
                return new(false, Error: await AuthApi.ReadErrorAsync(response, token), Status: response.StatusCode);
            return new(true, CommandHeaders.ReadVersion(response), Status: response.StatusCode);
        }
        catch (Exception e) when (AuthApi.IsTransportFailure(e, token))
        {
            return new(false, Error: new(ApiError.Network), Status: HttpStatusCode.ServiceUnavailable);
        }
    }

    public Task<CaseResult<PartyList>> GetPartiesAsync(Guid caseId, CancellationToken token) =>
        GetAsync<PartyList>(caseId, "parties", token);

    public Task<CaseResult<PolicyList>> GetPoliciesAsync(Guid caseId, CancellationToken token) =>
        GetAsync<PolicyList>(caseId, "insurance-policies", token);

    public Task<CaseResult<DuplicateCandidateList>> GetCandidatesAsync(Guid caseId, CancellationToken token) =>
        GetAsync<DuplicateCandidateList>(caseId, "duplicate-candidates", token);

    public Task<CaseResult<CaseReview>> GetReviewAsync(Guid caseId, CancellationToken token) =>
        GetAsync<CaseReview>(caseId, "review", token);

    public Task<CaseResult<DocumentRequestList>> GetDocumentRequestsAsync(Guid caseId, CancellationToken token) =>
        GetAsync<DocumentRequestList>(caseId, "document-requests", token);

    public Task<CaseResult<CaseDocumentRequest>> GetDocumentRequestAsync(Guid caseId, Guid requestId, CancellationToken token) =>
        GetAsync<CaseDocumentRequest>(caseId, $"document-requests/{requestId}", token);

    public Task<CaseResult<PartyList>> ReplacePartiesAsync(Guid caseId, PartyList body, string tag, CancellationToken token) =>
        SendAsync<PartyList>(caseId, "parties", HttpMethod.Put, body, "If-Match", tag, HttpStatusCode.OK, token);

    public Task<CaseResult<PolicyList>> ReplacePoliciesAsync(Guid caseId, PolicyList body, string tag, CancellationToken token) =>
        SendAsync<PolicyList>(caseId, "insurance-policies", HttpMethod.Put, body, "If-Match", tag, HttpStatusCode.OK, token);

    public Task<CaseResult<CaseItem>> MarkDuplicateAsync(
        Guid caseId, Guid originalCaseId, string reason, string tag, CancellationToken token) =>
        SendAsync<CaseItem>(caseId, "duplicate", HttpMethod.Post, new { originalCaseId, reason },
            "If-Match", tag, HttpStatusCode.OK, token);

    public Task<CaseResult<CaseReview>> ConfirmReviewAsync(Guid caseId, string? note, string tag, CancellationToken token) =>
        SendAsync<CaseReview>(caseId, "review/confirm", HttpMethod.Post, new ConfirmReviewBody(note),
            "If-Match", tag, HttpStatusCode.OK, token);

    public Task<CaseResult<CaseDocumentRequest>> CreateDocumentRequestAsync(
        Guid caseId, IReadOnlyList<DocumentRequestItemInput> items, string key, CancellationToken token) =>
        SendAsync<CaseDocumentRequest>(caseId, "document-requests", HttpMethod.Post, new { items },
            "Idempotency-Key", key, HttpStatusCode.Created, token);

    public Task<CaseResult<CaseDocumentRequest>> CancelDocumentRequestAsync(
        Guid caseId, Guid requestId, string reason, string tag, CancellationToken token) =>
        SendAsync<CaseDocumentRequest>(caseId, $"document-requests/{requestId}/cancel", HttpMethod.Post, new { reason },
            "If-Match", tag, HttpStatusCode.OK, token);

    private async Task<CaseResult<T>> GetAsync<T>(Guid caseId, string segment, CancellationToken token)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync($"api/cases/{caseId}/{segment}", token);
            return await CaseApi.ReadAsync<T>(response, HttpStatusCode.OK, token);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, token))
        {
            return CaseApi.Offline<T>();
        }
    }

    private async Task<CaseResult<T>> SendAsync<T>(
        Guid caseId, string segment, HttpMethod method, object body, string header, string value,
        HttpStatusCode expected, CancellationToken token)
    {
        try
        {
            using JsonContent content = JsonContent.Create(body);
            using HttpResponseMessage response = await auth.SendProtectedAsync(method, $"api/cases/{caseId}/{segment}",
                content, request => request.Headers.TryAddWithoutValidation(header, value), token);
            return await CaseApi.ReadAsync<T>(response, expected, token);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, token))
        {
            return CaseApi.Offline<T>();
        }
    }

    private sealed record ConfirmReviewBody([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note);
}
