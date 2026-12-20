using System.Text.Json.Serialization;

namespace InsuranceClaims.Modules.Asm.Api;

// The bodies of the assessment API. Contract: wwwroot/openapi/assessments.json in the host.

internal sealed record ReasonRequest(string? Reason);
internal sealed record FinancialReassessmentRequest(Guid? PreviousAssignmentId, int? PreviousReportVersion, string? Reason);
internal sealed record DirectFinancialReassessmentRequest(
    Guid? PreviousAssignmentId, int? PreviousReportVersion, string? Reason, Guid? AssessorAccountId);

internal sealed record ReportDraftRequest(
    long? EstimatedFinancialAmountRials, string? Notes, IReadOnlyList<Guid>? AttachmentIds,
    IReadOnlyList<VehicleDamageItem>? DamageItems = null);

internal sealed record VehicleDamageItem(int VehiclePosition, string Description, IReadOnlyList<Guid> AttachmentIds);

/// <summary>The least an assessor needs to decide (BR-051): no names, numbers or address.</summary>
internal sealed record OfferCase(string? AccidentKind, string? LossKind, IReadOnlyList<string> VehicleModels);

internal sealed record OfferResponse(
    Guid OfferId,
    Guid CaseId,
    string State,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OfferCase? Case = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReassessmentScope = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ReassessmentReference? PreviousReport = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IsDirectAssignment = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RoundResolution? Resolution = null);

internal sealed record RoundResolutionInput(string? Outcome, string? Reason);
internal sealed record RoundResolution(string Outcome, string Reason, DateTimeOffset ResolvedAt, Guid ResolvedByAccountId);

internal sealed record ReassessmentReference(Guid AssignmentId, int VersionNumber, string Reason);

internal sealed record OfferListResponse(IReadOnlyList<OfferResponse> Items);

internal sealed record AssignmentCase(
    string? AccidentKind,
    string? LossKind,
    IReadOnlyList<string> VehicleModels,
    DateTimeOffset? AccidentOccurredAt,
    string? Address);

internal sealed record AssignmentResponse(
    Guid AssignmentId,
    Guid CaseId,
    Guid OfferId,
    string State,
    DateTimeOffset AcceptedAt,
    Guid AcceptedByAccountId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? RevokedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RevocationReason,
    string Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AssignmentCase? Case = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReassessmentScope = null,
    string ProgressState = "Assigned");

internal sealed record AssignmentProgressInput(string? State, string? Reason);

internal sealed record AssignmentListResponse(IReadOnlyList<AssignmentResponse> Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? NextOffset);

internal sealed record ReportVersionResponse(
    int VersionNumber,
    string State,
    long? EstimatedFinancialAmountRials,
    string? Notes,
    IReadOnlyList<Guid> AttachmentIds,
    DateTimeOffset CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? SubmittedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ReviewedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CorrectionReason,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? SubmittedByAccountId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ReviewedByAccountId,
    IReadOnlyList<ReportAttachmentVersion> AttachmentVersions, IReadOnlyList<VehicleDamageItem> DamageItems);

internal sealed record ReportAttachmentVersion(Guid DocumentId, Guid DocumentVersionId);

internal sealed record ReportResponse(AssignmentResponse Assignment, IReadOnlyList<ReportVersionResponse> Versions);

internal sealed record CaseAssessmentResponse(
    IReadOnlyList<OfferResponse> Offers, IReadOnlyList<ReportResponse> Assignments, CaseAssessmentPermissions Permissions);

internal sealed record CaseAssessmentPermissions(bool ManageOffers, bool OfferReassessment, bool AssignReassessment,
    bool RevokeAssignments, bool ResolveRounds, bool ReviewReports);
