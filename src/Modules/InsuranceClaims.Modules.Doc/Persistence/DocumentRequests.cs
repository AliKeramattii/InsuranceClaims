namespace InsuranceClaims.Modules.Doc.Persistence;

/// <summary>A request for documents or information on a case (26:186). Cancelled requests are kept.</summary>
internal sealed class DocumentRequest
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public required string State { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid CreatedByAccountId { get; set; }
    public Guid? SourceAssignmentId { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public Guid? CancelledByAccountId { get; set; }
    public string? CancellationReason { get; set; }

    /// <summary>Concurrency version, exposed as the ETag.</summary>
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class DocumentRequestItem
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public Guid ItemId { get; set; }
    public int Position { get; set; }
    public required string Description { get; set; }
    public string? Category { get; set; }
    public bool? IsRequired { get; set; }

    /// <summary>A party of the case when the request was made. The party belongs to another module.</summary>
    public Guid? RecipientPartyId { get; set; }
}

internal sealed class DocumentRequestItemReview
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public Guid ItemId { get; set; }
    public int Sequence { get; set; }
    public Guid DocumentId { get; set; }
    public Guid VersionId { get; set; }
    public required string Outcome { get; set; }
    public required string Reason { get; set; }
    public Guid ReviewedByAccountId { get; set; }
    public DateTimeOffset ReviewedAt { get; set; }
}

/// <summary>A personal response to one addressed item, bound to its exact uploaded version and grant.</summary>
internal sealed class DocumentRequestSubmission
{
    public const string DocumentCategory = "DocumentRequestResponse";

    public Guid OwnerTenantId { get; init; }
    public Guid CaseId { get; init; }
    public Guid RequestId { get; init; }
    public Guid ItemId { get; init; }
    public int Sequence { get; init; }
    public Guid RecipientPartyId { get; init; }
    public Guid GrantId { get; init; }
    public Guid DocumentId { get; init; }
    public Guid VersionId { get; init; }
    public DateTimeOffset SubmittedAt { get; init; }
}
