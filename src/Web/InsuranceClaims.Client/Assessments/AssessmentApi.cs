using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using InsuranceClaims.Client.Auth;
using InsuranceClaims.Client.Cases;

namespace InsuranceClaims.Client.Assessments;

public sealed record BodilyStage(string State, int ReportVersion, Guid? RoundId, DateTimeOffset? ExpiresAt);
public sealed record OfferFacts(string? AccidentKind, string? LossKind, IReadOnlyList<string> VehicleModels);
public sealed record DeclinedOffer(Guid OfferId, bool Declined);
public sealed record AssignmentRecipient(Guid PartyId, string Side, int? VehiclePosition);
public sealed record AssignmentPolicy(string Side, string Coverage);
public sealed record RequestedItem(string Description, bool Responded);
public sealed record AssignmentRequest(Guid RequestId, string State, DateTimeOffset CreatedAt, RequestedItem[] Items);
public sealed record AssignmentDocuments(AssignmentRecipient[] Recipients, AssignmentPolicy[] Policies, AssignmentRequest[] Requests);
public sealed record DocumentReceipt(Guid RequestId);
public sealed record AssignmentFacts(string? AccidentKind, string? LossKind, IReadOnlyList<string> VehicleModels,
    DateTimeOffset? AccidentOccurredAt, string? Address);
public sealed record RoundResolution(string Outcome, string Reason, DateTimeOffset ResolvedAt, Guid ResolvedByAccountId);
public sealed record PreviousAssessment(Guid AssignmentId, int VersionNumber, string Reason);

public sealed record AssessmentOffer(Guid OfferId, string State, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt,
    string Version, OfferFacts? Case, string? ReassessmentScope, PreviousAssessment? PreviousReport,
    bool IsDirectAssignment, RoundResolution? Resolution);

public sealed record AssessmentAssignment(Guid AssignmentId, Guid CaseId, Guid OfferId, string State,
    DateTimeOffset AcceptedAt, Guid AcceptedByAccountId, string Version, AssignmentFacts? Case,
    string ProgressState, string? RevocationReason, DateTimeOffset? RevokedAt, string? ReassessmentScope);

public sealed record EvidenceVersion(Guid DocumentId, Guid DocumentVersionId);
public sealed record VehicleDamageItem(int VehiclePosition, string Description, IReadOnlyList<Guid> AttachmentIds);
public sealed record AssessmentVersion(int VersionNumber, string State, long? EstimatedFinancialAmountRials,
    string? Notes, IReadOnlyList<Guid> AttachmentIds, IReadOnlyList<EvidenceVersion> AttachmentVersions,
    DateTimeOffset CreatedAt, DateTimeOffset? SubmittedAt, DateTimeOffset? ReviewedAt, string? CorrectionReason,
    Guid? SubmittedByAccountId, Guid? ReviewedByAccountId, IReadOnlyList<VehicleDamageItem>? DamageItems = null);

public sealed record AssessmentReport(AssessmentAssignment Assignment, [property: JsonRequired] IReadOnlyList<AssessmentVersion> Versions);
public sealed record AssessmentPermissions(bool ManageOffers, bool OfferReassessment, bool AssignReassessment,
    bool RevokeAssignments, bool ResolveRounds, bool ReviewReports);
public sealed record CaseAssessment([property: JsonRequired] IReadOnlyList<AssessmentOffer> Offers,
    [property: JsonRequired] IReadOnlyList<AssessmentReport> Assignments, AssessmentPermissions? Permissions);
/// <summary>Two codes, no report: where the assessment stands and who acts next ("You" is this session).</summary>
public sealed record AssessmentStatus([property: JsonRequired] string Status, [property: JsonRequired] string Turn);
public sealed record AssessmentProgress(Guid ChangeId, string BeforeState, string AfterState, string? Reason,
    Guid ActorAccountId, DateTimeOffset OccurredAt);

public sealed class AssessmentApi(HttpClient http, AuthApi auth)
{
    public Task<CaseResult<CasePage<AssessmentOffer>>> OffersAsync(CancellationToken token) =>
        GetAsync<CasePage<AssessmentOffer>>("api/assessment-offers/mine", token);

    public Task<CaseResult<CasePage<AssessmentAssignment>>> AssignmentsAsync(string? state, int offset, int limit, CancellationToken token) =>
        GetAsync<CasePage<AssessmentAssignment>>($"api/assignments/mine?offset={offset}&limit={limit}" +
            (string.IsNullOrEmpty(state) ? "" : $"&state={Uri.EscapeDataString(state)}"), token);

    public Task<CaseResult<AssessmentReport>> ReportAsync(Guid id, CancellationToken token) =>
        GetAsync<AssessmentReport>($"api/assignments/{id}/report", token);

    public Task<CaseResult<BodilyStage>> BodilyAsync(Guid id, string audience, CancellationToken token) =>
        GetAsync<BodilyStage>($"api/cases/{id}/bodily-assessment/{audience}", token);

    public Task<CaseResult<BodilyStage>> AdvanceBodilyAsync(Guid id, string action, Guid evidenceId, Guid evidenceVersionId,
        Guid? targetAssessorId, string tag, string key, CancellationToken token) =>
        SendAsync<BodilyStage>(HttpMethod.Post, $"api/cases/{id}/bodily-assessment/{action}",
            new { evidenceId, evidenceVersionId, targetAssessorId }, new(Version: tag, IdempotencyKey: key), HttpStatusCode.OK, token);

    public Task<CaseResult<AssessmentStatus>> StatusAsync(Guid id, CancellationToken token) =>
        GetAsync<AssessmentStatus>($"api/cases/{id}/assessment/status", token);

    public Task<CaseResult<CaseAssessment>> CaseAsync(Guid id, CancellationToken token) =>
        GetAsync<CaseAssessment>($"api/cases/{id}/assessment", token);

    public Task<CaseResult<CasePage<AssessmentProgress>>> HistoryAsync(Guid caseId, Guid assignmentId, int offset, CancellationToken token) =>
        GetAsync<CasePage<AssessmentProgress>>($"api/cases/{caseId}/assessment/assignments/{assignmentId}/progress-history?offset={offset}", token);

    public Task<CaseResult<DeclinedOffer>> DeclineAsync(AssessmentOffer offer, string key, CancellationToken token) =>
        SendAsync<DeclinedOffer>(HttpMethod.Post, $"api/assessment-offers/{offer.OfferId}/decline", null,
            new(Version: $"\"{offer.Version}\"", IdempotencyKey: key), HttpStatusCode.OK, token);

    public Task<CaseResult<AssignmentDocuments>> DocumentsAsync(Guid assignment, CancellationToken token) =>
        GetAsync<AssignmentDocuments>($"api/assignments/{assignment}/document-requests", token);

    public Task<CaseResult<DocumentReceipt>> RequestAsync(Guid assignment, Guid recipient, string description,
        string key, CancellationToken token) =>
        CreateAsync<DocumentReceipt>($"api/assignments/{assignment}/document-requests",
            new { items = new[] { new { recipientPartyId = recipient, description } } }, key, token);

    public Task<CaseResult<AssessmentAssignment>> AcceptAsync(Guid offer, string key, CancellationToken token) =>
        CreateAsync<AssessmentAssignment>($"api/assessment-offers/{offer}/accept", null, key, token);

    public Task<CaseResult<AssessmentOffer>> OfferAsync(Guid id, string key, CancellationToken token) =>
        CreateAsync<AssessmentOffer>($"api/cases/{id}/assessment-offers", null, key, token);

    public Task<CaseResult<AssessmentOffer>> ReassessAsync(Guid id, Guid previousAssignmentId, int previousReportVersion,
        string reason, string key, CancellationToken token) =>
        CreateAsync<AssessmentOffer>($"api/cases/{id}/financial-reassessment-offers",
            new { previousAssignmentId, previousReportVersion, reason }, key, token);

    public Task<CaseResult<AssessmentAssignment>> AssignAsync(Guid id, Guid previousAssignmentId, int previousReportVersion,
        string reason, Guid assessorAccountId, string key, CancellationToken token) =>
        CreateAsync<AssessmentAssignment>($"api/cases/{id}/financial-reassessment-assignments",
            new { previousAssignmentId, previousReportVersion, reason, assessorAccountId }, key, token);

    public Task<CaseResult<AssessmentOffer>> RevokeOfferAsync(Guid id, string reason, string tag, CancellationToken token) =>
        ChangeAsync<AssessmentOffer>(HttpMethod.Post, $"api/assessment-offers/{id}/revoke", new { reason }, tag, token);

    public Task<CaseResult<AssessmentAssignment>> RevokeAssignmentAsync(Guid id, string reason, string tag, CancellationToken token) =>
        ChangeAsync<AssessmentAssignment>(HttpMethod.Post, $"api/assignments/{id}/revoke", new { reason }, tag, token);

    public Task<CaseResult<RoundResolution>> ResolveAsync(Guid caseId, Guid offerId, string outcome, string reason, string tag, CancellationToken token) =>
        ChangeAsync<RoundResolution>(HttpMethod.Post, $"api/cases/{caseId}/assessment-rounds/{offerId}/resolve", new { outcome, reason }, tag, token);

    public Task<CaseResult<AssessmentReport>> ProgressAsync(Guid id, string state, string? reason, string tag, CancellationToken token) =>
        ChangeAsync<AssessmentReport>(HttpMethod.Put, $"api/assignments/{id}/progress", new { state, reason }, tag, token);

    public Task<CaseResult<AssessmentReport>> SaveAsync(Guid id, long? estimatedFinancialAmountRials, string? notes,
        IReadOnlyList<Guid> attachmentIds, string tag, CancellationToken token, IReadOnlyList<VehicleDamageItem>? damageItems = null) =>
        ChangeAsync<AssessmentReport>(HttpMethod.Put, $"api/assignments/{id}/report",
            new { estimatedFinancialAmountRials, notes, attachmentIds, damageItems }, tag, token);

    public Task<CaseResult<AssessmentReport>> SubmitAsync(Guid id, string tag, CancellationToken token) =>
        ChangeAsync<AssessmentReport>(HttpMethod.Post, $"api/assignments/{id}/report/submit", null, tag, token);

    public Task<CaseResult<AssessmentReport>> ApproveAsync(Guid id, int version, string tag, CancellationToken token) =>
        ChangeAsync<AssessmentReport>(HttpMethod.Post, $"api/assignments/{id}/report/versions/{version}/approve", null, tag, token);

    public Task<CaseResult<AssessmentReport>> CorrectAsync(Guid id, string reason, string tag, CancellationToken token) =>
        ChangeAsync<AssessmentReport>(HttpMethod.Post, $"api/assignments/{id}/report/request-correction", new { reason }, tag, token);

    private Task<CaseResult<T>> CreateAsync<T>(string path, object? body, string key, CancellationToken token) =>
        SendAsync<T>(HttpMethod.Post, path, body, new(IdempotencyKey: key), HttpStatusCode.Created, token);

    private Task<CaseResult<T>> ChangeAsync<T>(HttpMethod method, string path, object? body, string tag, CancellationToken token) =>
        SendAsync<T>(method, path, body, new(Version: tag), HttpStatusCode.OK, token);

    private async Task<CaseResult<T>> GetAsync<T>(string path, CancellationToken token)
    {
        try
        {
            using HttpResponseMessage response = await http.GetAsync(path, token);
            return await CaseApi.ReadAsync<T>(response, HttpStatusCode.OK, token);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, token))
        {
            return CaseApi.Offline<T>();
        }
    }

    private async Task<CaseResult<T>> SendAsync<T>(HttpMethod method, string path, object? body, CommandHeaders headers,
        HttpStatusCode expected, CancellationToken token)
    {
        try
        {
            using JsonContent? content = body is null ? null : JsonContent.Create(body);
            using HttpResponseMessage response = await auth.SendProtectedAsync(method, path, content, headers.Apply, token);
            return await CaseApi.ReadAsync<T>(response, expected, token);
        }
        catch (Exception error) when (AuthApi.IsTransportFailure(error, token))
        {
            return CaseApi.Offline<T>();
        }
    }
}
