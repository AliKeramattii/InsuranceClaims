namespace InsuranceClaims.Modules.Case.Persistence;

// Original instructions and relationship version never change. Status and acceptance are serialized by rowversion.
internal sealed class Intake
{
    public Guid OwnerTenantId { get; init; }
    public Guid IntakeId { get; init; }
    public Guid SenderAccountId { get; init; }
    public Guid? InsurerOrganizationId { get; init; }
    public Guid? RelationshipId { get; init; }
    public Guid? ProposalVersionId { get; init; }
    public Guid? EvidenceId { get; init; }
    public required string SubmissionKey { get; init; }
    public required string Original { get; init; }
    public DateTimeOffset SubmittedAt { get; init; }
    public required string State { get; set; }
    public Guid? RegisteredCaseId { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

internal sealed class IntakeDecision
{
    public Guid OwnerTenantId { get; init; }
    public Guid IntakeId { get; init; }
    public int Sequence { get; init; }
    public Guid ActorAccountId { get; init; }
    public required string Outcome { get; init; }
    public required string Reason { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
}
