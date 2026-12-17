namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed class ClaimRequest
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public string State { get; set; } = "Draft";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public string? CancellationReason { get; set; }
    public Guid? ReplacesRequestId { get; set; }
    public string? ReplacementReason { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class ClaimVersion
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public int VersionNumber { get; set; }
    public string? ClaimKind { get; set; }
    public Guid? RecipientPartyId { get; set; }
    public Guid? AssessmentAssignmentId { get; set; }
    public int? AssessmentReportVersion { get; set; }
    public Guid? InsurerOrganizationId { get; set; }
    public string? PolicySide { get; set; }
    public string? PolicyCoverage { get; set; }
    public string? RevisionReason { get; set; }
}

internal sealed class ClaimDraftItem
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public int ClaimVersionNumber { get; set; }
    public Guid ItemId { get; set; }
    public int Position { get; set; }
    public required string Description { get; set; }
    public Guid? AffectedPartyId { get; set; }
}
