namespace InsuranceClaims.Modules.Asm.Persistence;

/// <summary>The allocation record for an offer or a direct reassessment assignment.</summary>
internal sealed class AssessmentOffer
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid OfferId { get; set; }

    /// <summary>Open, Accepted, Revoked or Expired. An open offer past its deadline counts as expired.</summary>
    public required string State { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByAccountId { get; set; }

    /// <summary>Recorded per offer; changing the default never rewrites it (BR-075).</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? RevokedByAccountId { get; set; }
    public string? RevocationReason { get; set; }
    public Guid? PreviousAssignmentId { get; set; }
    public int? PreviousReportVersion { get; set; }
    public string? ReassessmentReason { get; set; }
    public bool IsDirectAssignment { get; set; }
    public string? ResolutionOutcome { get; set; }
    public string? ResolutionReason { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public Guid? ResolvedByAccountId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class OfferDecline
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid OfferId { get; set; }
    public Guid AccountId { get; set; }
    public DateTimeOffset DeclinedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>The responsibility of one assessor for a case, from an accepted offer.</summary>
internal sealed class Assignment
{
    internal const string Assigned = "Assigned";
    internal const string InProgress = "InProgress";
    internal const string AwaitingDocuments = "AwaitingDocuments";

    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid AssignmentId { get; set; }
    public Guid OfferId { get; set; }

    /// <summary>Active, Submitted, Completed or Revoked.</summary>
    public required string State { get; set; }
    public string ProgressState { get; set; } = Assigned;

    /// <summary>The assessor: whoever accepted.</summary>
    public Guid AcceptedByAccountId { get; set; }

    public DateTimeOffset AcceptedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? RevokedByAccountId { get; set; }
    public string? RevocationReason { get; set; }

    /// <summary>Set with every change of the report, so that one ETag covers both.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    public byte[] RowVersion { get; set; } = [];
}

internal sealed class AssignmentProgressChange
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid AssignmentId { get; set; }
    public Guid ChangeId { get; set; }
    public required string BeforeState { get; set; }
    public required string AfterState { get; set; }
    public string? Reason { get; set; }
    public Guid ActorAccountId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

/// <summary>One version of the report. A submitted version is never rewritten (BR-054). Q-063 is open.</summary>
internal sealed class ReportVersion
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid AssignmentId { get; set; }
    public int VersionNumber { get; set; }

    /// <summary>Draft, Submitted, Approved or CorrectionRequested.</summary>
    public required string State { get; set; }

    /// <summary>An estimate only: never an approved or paid amount.</summary>
    public long? EstimatedFinancialAmountRials { get; set; }

    public string? Notes { get; set; }
    public string? DamageItemsJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public Guid? SubmittedByAccountId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public Guid? ReviewedByAccountId { get; set; }
    public string? CorrectionReason { get; set; }
}

/// <summary>A file of the case named by a report version. The document belongs to another module.</summary>
internal sealed class ReportAttachment
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid AssignmentId { get; set; }
    public int VersionNumber { get; set; }
    public Guid DocumentId { get; set; }
    public Guid? DocumentVersionId { get; set; }
}
