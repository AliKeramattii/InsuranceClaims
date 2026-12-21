namespace InsuranceClaims.Modules.Case.Persistence;

// An application identifies a private external evidence version, never a caller-selected case.
internal sealed class Representation
{
    public Guid OwnerTenantId { get; init; }
    public Guid RequestId { get; init; }
    public Guid ApplicantId { get; init; }
    public Guid EvidenceId { get; init; }
    public Guid EvidenceVersionId { get; init; }
    public DateTimeOffset RequestedAt { get; init; }
    public Guid? CaseId { get; set; }
    public Guid? PartyId { get; set; }
    public Guid? ReviewerId { get; set; }
    public Guid? DecisionId { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public DateTimeOffset? EffectiveFrom { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public Guid? RevokedBy { get; set; }
    public Guid? RevocationId { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
