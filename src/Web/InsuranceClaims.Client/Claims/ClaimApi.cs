using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using InsuranceClaims.Client.Auth;
using InsuranceClaims.Client.Cases;

namespace InsuranceClaims.Client.Claims;

public sealed record ClaimPermissions(bool Manage, bool Submit, bool Revise, bool Replace, bool ReadFinance)
{
    public bool CancelDraft { get; init; }
    public bool CancellationEvidenceConfigured { get; init; }
    public bool Object { get; init; }
    public bool ReviewObjection { get; init; }
    public bool ObjectionEvidenceConfigured { get; init; }
    public bool RecordDisposition { get; init; }
    public bool DispositionEvidenceConfigured { get; init; }
    public bool RecordPayment { get; init; }
    public bool PaymentEvidenceConfigured { get; init; }
    public bool ReportExternalPayment { get; init; }
    public bool CorrectPayment { get; init; }
    public bool VoidPayment { get; init; }
    public bool PaymentChangeEvidenceConfigured { get; init; }
    public bool ReportDiscrepancy { get; init; }
    public bool ResolveDiscrepancy { get; init; }
    public bool DiscrepancyEvidenceConfigured { get; init; }
}
public sealed record ClaimSummary(Guid RequestId, string State, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int? VersionNumber);
public sealed record ClaimList([property: JsonRequired] IReadOnlyList<ClaimSummary> Items, ClaimPermissions? Permissions, int? NextOffset = null);
public sealed record PolicySlot(string Side, string Coverage);
public sealed record ClaimDetail(Guid CaseId, Guid RequestId, string State, int VersionNumber, string? ClaimKind,
    Guid? RecipientPartyId, Guid? AssessmentAssignmentId, int? AssessmentReportVersion, Guid? InsurerOrganizationId,
    PolicySlot? PolicySlot, string? RevisionReason, Guid? ReplacesRequestId, string? ReplacementReason,
    string? CancellationReason = null);
public sealed record ClaimInput(string? ClaimKind, Guid? RecipientPartyId, Guid? AssessmentAssignmentId, int? AssessmentReportVersion);
public sealed record ClaimItem(Guid? ItemId, string Description, Guid? AffectedPartyId);
public sealed record ClaimItems([property: JsonRequired] IReadOnlyList<ClaimItem> Items);
public sealed record InsurerOption(Guid OrganizationId, string DisplayName);
public sealed record ClaimDestination(Guid? InsurerOrganizationId, [property: JsonRequired] IReadOnlyList<InsurerOption> AvailableInsurers);
public sealed record ClaimReadiness([property: JsonRequired] IReadOnlyList<string> Blockers);
public sealed record ClaimActivity(string ActionCode, DateTimeOffset OccurredAt, string? ResourceVersion);
public sealed record ClaimOutcome(int ClaimVersionNumber, string Outcome, string? Reason, DateTimeOffset OccurredAt);
public sealed record ReferralRow(Guid ReferralId, int ClaimVersionNumber, DateTimeOffset SubmittedAt, string? State);
public sealed record ReferralPermissions(bool StartReview, bool Respond, bool ApproveInitialAmount, bool AmountEvidenceConfigured);
public sealed record ReferralEvent(string Outcome, string? Reason, DateTimeOffset OccurredAt);
public sealed record ReferralBasis(string? ClaimKind, PolicySlot? PolicySlot, Guid? AssessmentAssignmentId,
    int? AssessmentReportVersion);
public sealed record ReferralDetail(Guid ReferralId, int ClaimVersionNumber, DateTimeOffset SubmittedAt, string State,
    IReadOnlyList<ReferralEvent>? History, ReferralPermissions? Permissions, string? ApprovedAmountRials, ReferralBasis? Basis);
public sealed record AmountInput(int ClaimVersionNumber, string AmountRials, Guid EvidenceDocumentId, Guid EvidenceVersionId);
public sealed record ApprovedAmount(string AmountRials);

public sealed partial class ClaimApi(HttpClient http, AuthApi auth)
{
    public Task<CaseResult<ClaimList>> ListAsync(Guid caseId, CancellationToken token, int offset = 0) =>
        GetAsync<ClaimList>(Path(caseId) + (offset == 0 ? "" : $"?offset={offset}"), token);

    public Task<CaseResult<ClaimDetail>> CreateAsync(Guid caseId, string key, CancellationToken token) =>
        WriteAsync<ClaimDetail>(HttpMethod.Post, Path(caseId), null, new(IdempotencyKey: key), HttpStatusCode.Created, token);

    public Task<CaseResult<ClaimDetail>> GetClaimAsync(Guid caseId, Guid id, CancellationToken token) =>
        GetAsync<ClaimDetail>(Path(caseId, id), token);

    public Task<CaseResult<ClaimItems>> ItemsAsync(Guid caseId, Guid id, CancellationToken token) =>
        GetAsync<ClaimItems>(Path(caseId, id) + "/items", token);

    public Task<CaseResult<ClaimDestination>> DestinationAsync(Guid caseId, Guid id, CancellationToken token) =>
        GetAsync<ClaimDestination>(Path(caseId, id) + "/referral-destination", token);

    public Task<CaseResult<ClaimReadiness>> ReadinessAsync(Guid caseId, Guid id, CancellationToken token) =>
        GetAsync<ClaimReadiness>(Path(caseId, id) + "/submission-readiness", token);

    public Task<CaseResult<CasePage<ClaimActivity>>> HistoryAsync(Guid caseId, Guid id, int offset, CancellationToken token) =>
        GetAsync<CasePage<ClaimActivity>>(Path(caseId, id) + $"/history?offset={offset}&limit=15", token);

    public Task<CaseResult<ClaimOutcome>> OutcomeAsync(Guid caseId, Guid id, int version, CancellationToken token) =>
        GetAsync<ClaimOutcome>(Path(caseId, id) + $"/responses/{version}", token);

    public Task<CaseResult<FinancialSummary>> AmountsAsync(Guid caseId, Guid id, CancellationToken token) =>
        GetAsync<FinancialSummary>(Path(caseId, id) + "/financial-summary", token);

    public Task<CaseResult<ClaimDetail>> SaveAsync(Guid caseId, Guid id, ClaimInput input, string tag, CancellationToken token) =>
        ChangeAsync<ClaimDetail>(HttpMethod.Put, Path(caseId, id), input, tag, token);

    public Task<CaseResult<ClaimItems>> SaveItemsAsync(Guid caseId, Guid id, ClaimItems items, string tag, CancellationToken token) =>
        ChangeAsync<ClaimItems>(HttpMethod.Put, Path(caseId, id) + "/items", items, tag, token);

    public Task<CaseResult<ClaimDetail>> SetSlotAsync(Guid caseId, Guid id, PolicySlot? policySlot, string tag, CancellationToken token) =>
        ChangeAsync<ClaimDetail>(HttpMethod.Put, Path(caseId, id) + "/policy-slot", new { policySlot }, tag, token);

    public Task<CaseResult<ClaimDetail>> SetDestinationAsync(Guid caseId, Guid id, Guid? insurerOrganizationId, string tag, CancellationToken token) =>
        ChangeAsync<ClaimDetail>(HttpMethod.Put, Path(caseId, id) + "/referral-destination", new { insurerOrganizationId }, tag, token);

    public Task<CaseResult<ClaimDetail>> SubmitAsync(Guid caseId, Guid id, string tag, CancellationToken token) =>
        ChangeAsync<ClaimDetail>(HttpMethod.Post, Path(caseId, id) + "/submit", null, tag, token);

    public Task<CaseResult<ClaimDetail>> ReviseAsync(Guid caseId, Guid id, string reason, string tag, CancellationToken token) =>
        ChangeAsync<ClaimDetail>(HttpMethod.Post, Path(caseId, id) + "/revise", new { reason }, tag, token);

    public Task<CaseResult<ClaimDetail>> ReplaceAsync(Guid caseId, Guid id, string reason, string tag, string key, CancellationToken token) =>
        WriteAsync<ClaimDetail>(HttpMethod.Post, Path(caseId, id) + "/replacement", new { reason },
            new(Version: tag, IdempotencyKey: key), HttpStatusCode.Created, token);

    public Task<CaseResult<CasePage<ReferralRow>>> QueueAsync(int offset, int limit, CancellationToken token,
        string state = "", Guid? id = null) =>
        GetAsync<CasePage<ReferralRow>>($"api/insurer/claim-referrals?offset={offset}&limit={limit}"
            + (state.Length == 0 ? "" : "&state=" + Uri.EscapeDataString(state))
            + (id == null ? "" : $"&id={id:D}"), token);

    public Task<CaseResult<ReferralDetail>> GetReferralAsync(Guid id, CancellationToken token) =>
        GetAsync<ReferralDetail>(ReferralPath(id), token);

    public Task<CaseResult<ReferralDetail>> StartReviewAsync(Guid id, int claimVersionNumber, string tag, CancellationToken token) =>
        ChangeAsync<ReferralDetail>(HttpMethod.Post, ReferralPath(id) + "/review", new { claimVersionNumber }, tag, token);

    public Task<CaseResult<ReferralDetail>> RespondAsync(Guid id, int claimVersionNumber, string outcome, string? reason,
        string tag, CancellationToken token) =>
        ChangeAsync<ReferralDetail>(HttpMethod.Post, ReferralPath(id) + "/response", new { claimVersionNumber, outcome, reason }, tag, token);

    public Task<CaseResult<ApprovedAmount>> ApproveAmountAsync(Guid id, AmountInput input, string tag, string freshCode, CancellationToken token) =>
        WriteAsync<ApprovedAmount>(HttpMethod.Post, ReferralPath(id) + "/approved-amount", input,
            new(Version: tag, FreshCode: freshCode), HttpStatusCode.OK, token);

    private static string Path(Guid caseId, Guid? id = null) =>
        id is { } requestId ? $"api/cases/{caseId}/claims/{requestId}" : $"api/cases/{caseId}/claims";

    private static string ReferralPath(Guid id) => $"api/insurer/claim-referrals/{id}";

    private Task<CaseResult<T>> ChangeAsync<T>(HttpMethod method, string path, object? body, string tag, CancellationToken token) =>
        WriteAsync<T>(method, path, body, new(Version: tag), HttpStatusCode.OK, token);

    private async Task<CaseResult<T>> GetAsync<T>(string path, CancellationToken token)
    {
        try
        {
            using HttpResponseMessage answer = await http.GetAsync(path, token);
            return await CaseApi.ReadAsync<T>(answer, HttpStatusCode.OK, token);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, token))
        {
            return CaseApi.Offline<T>();
        }
    }

    private async Task<CaseResult<T>> WriteAsync<T>(HttpMethod method, string path, object? body, CommandHeaders headers,
        HttpStatusCode status, CancellationToken token)
    {
        try
        {
            using JsonContent? content = body is null ? null : JsonContent.Create(body);
            using HttpResponseMessage answer = await auth.SendProtectedAsync(method, path, content, headers.Apply, token);
            if (status == HttpStatusCode.NoContent && answer.StatusCode == status)
            {
                return new CaseResult<T>(default, Status: answer.StatusCode);
            }
            return await CaseApi.ReadAsync<T>(answer, status, token);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, token))
        {
            return CaseApi.Offline<T>();
        }
    }
}
