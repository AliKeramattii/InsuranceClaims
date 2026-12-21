using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using InsuranceClaims.Client.Auth;
using InsuranceClaims.Client.Cases;

namespace InsuranceClaims.Client.Claims;

public sealed record RecipientBalance(Guid PartyId, string AmountRials, string PaidRials, string BalanceRials);
public sealed record FinancialSummary(string? ApprovedAmountRials, [property: JsonRequired] string? PaidAmountRials,
    string? BalanceRials, string? OutstandingRials, string? OverpaymentRials, SettlementReadiness? Settlement,
    IReadOnlyList<string>? CancellationBlockers, IReadOnlyList<RecipientBalance>? Allocations = null);
public sealed record SettlementReadiness(int ClaimVersionNumber, int? ApprovedAmountVersion, string? ProposedOutcome,
    [property: JsonRequired] IReadOnlyList<string> Blockers);
public sealed record PaymentRow(Guid PaymentId, int VersionNumber, string State, DateOnly PaymentDate, string AmountRials);
public sealed record PaymentVersion(int VersionNumber, string State, DateOnly PaymentDate, string AmountRials,
    DateTimeOffset RecordedAt, int? AmountDecisionVersionNumber, Guid? RecipientPartyId,
    Guid? ReceiptDocumentId, Guid? ReceiptVersionId, Guid? ChangeEvidenceDocumentId, Guid? ChangeEvidenceVersionId,
    Guid PayerOrganizationId, Guid RecordingOrganizationId, string? Reason);
public sealed record AmountVersion(int VersionNumber, int ClaimVersionNumber, string AmountRials,
    Guid? EvidenceDocumentId, Guid? EvidenceVersionId, DateTimeOffset RecordedAt);
public sealed record VersionPage<T>([property: JsonRequired] IReadOnlyList<T> Items, int? NextBeforeVersion);
public sealed record Discrepancy(Guid DiscrepancyId, int PaymentVersionNumber, DateTimeOffset ReportedAt, string Reason,
    string State, DateTimeOffset? InvestigationStartedAt, string? InvestigationReason,
    DateTimeOffset? ResolvedAt, string? ResolutionReason, Guid? ResolutionEvidenceDocumentId, Guid? ResolutionEvidenceVersionId);
public sealed record DiscrepancyQueueRow(Guid DiscrepancyId, Guid CaseId, Guid RequestId, Guid? PaymentId,
    int? PaymentVersionNumber, DateTimeOffset ReportedAt);
public sealed record Disposition(int ClaimVersionNumber, string Outcome, string Reason, Guid EvidenceDocumentId,
    Guid EvidenceVersionId, DateTimeOffset RecordedAt);
public sealed record Objection(Guid ObjectionId, int ClaimVersionNumber, string State, string Reason,
    Guid? EvidenceDocumentId, Guid? EvidenceVersionId, DateTimeOffset RecordedAt);
public sealed record ObjectionReview(int Sequence, string State, string Reason,
    Guid? EvidenceDocumentId, Guid? EvidenceVersionId, DateTimeOffset RecordedAt);
public sealed record ClosureReadiness([property: JsonRequired] IReadOnlyList<string> Blockers, bool CanClose, bool CanReopen);
public sealed record ClosureEvent(Guid ChangeId, string ChangeKind, string? DecisionReason, DateTimeOffset OccurredAt,
    Guid ActorAccountId, ClosureSnapshot? Snapshot);
public sealed record ClosureSnapshot(Guid EvidenceDocumentId, Guid EvidenceVersionId, string CaseVersion,
    IReadOnlyList<ClosedClaimVersion> Claims, IReadOnlyList<ClosedPaymentVersion> Payments);
public sealed record ClosedClaimVersion(Guid RequestId, int ClaimVersionNumber, string State,
    string? Disposition, int? ApprovedAmountVersion);
public sealed record ClosedPaymentVersion(Guid RequestId, Guid PaymentId, int PaymentVersionNumber, string State);

public sealed partial class ClaimApi
{
    internal static string RequestPath(Guid caseId, Guid requestId) => Path(caseId, requestId);

    internal Task<CaseResult<T>> FinancialReadAsync<T>(string relativePath, CancellationToken token) =>
        GetAsync<T>(relativePath, token);

    internal Task<CaseResult<JsonElement>> FinancialCommandAsync(FinancialCommand command, object input,
        string? key, string? code, CancellationToken token) =>
        WriteAsync<JsonElement>(HttpMethod.Post, command.Path, input, new(command.Version, key, code),
            command.ExpectedStatus, token);
}
