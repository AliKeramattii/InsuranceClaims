namespace InsuranceClaims.Modules.Asm.Persistence;

// No medical content. Each event refers to a private reviewed package and an exact immutable version.
// A new offer after approval starts a new round without changing any previous report.
internal sealed class BodilyEvent
{
    public Guid OwnerTenantId { get; init; }
    public Guid CaseId { get; init; }
    public int Sequence { get; init; }
    public Guid RoundId { get; init; }
    public required string Action { get; init; }
    public required string State { get; init; }
    public Guid ActorId { get; init; }
    public Guid? AssessorId { get; init; }
    public Guid EvidenceId { get; init; }
    public Guid EvidenceVersionId { get; init; }
    public Guid AuthorityId { get; init; }
    public int ReportVersion { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public byte[] RowVersion { get; init; } = [];
}
