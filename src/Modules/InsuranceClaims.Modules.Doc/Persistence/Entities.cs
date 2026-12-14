namespace InsuranceClaims.Modules.Doc.Persistence;

// Fields follow docs/tasks/TASK-025-DATA_DICTIONARY.md (26:182, 26:183, 26:184).

internal sealed class Document
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid DocumentId { get; set; }
    public required string DocumentCategory { get; set; }
    public Guid? SourceAssignmentId { get; set; }
    public Guid? CurrentVersionId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class DocumentVersion
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid VersionId { get; set; }
    public Guid? PriorVersionId { get; set; }
    public Guid FileId { get; set; }
    public required string VersionDisposition { get; set; }
    public string? DisplayName { get; set; }
    public Guid CreatedByAccountId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class FileObject
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid FileId { get; set; }

    /// <summary>Internal pointer into private storage. Never a URL and never sent to a client.</summary>
    public required string StorageRef { get; set; }

    public long? ByteLength { get; set; }
    public string? ValidatedMediaType { get; set; }
    public byte[]? ContentSha256 { get; set; }
    public string? InspectionEvidenceRef { get; set; }
    public required string AvailabilityState { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
