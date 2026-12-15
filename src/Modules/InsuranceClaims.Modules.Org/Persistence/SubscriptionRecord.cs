namespace InsuranceClaims.Modules.Org.Persistence;

internal sealed class SubscriptionRecord
{
    public Guid SubscriptionRecordId { get; init; }
    public Guid OrganizationId { get; init; }
    public required string OrganizationType { get; init; }
    public int VersionNumber { get; init; }
    public DateTimeOffset PeriodStart { get; init; }
    public DateTimeOffset PeriodEnd { get; init; }
    public required string SubscriptionStatus { get; init; }
    public Guid DecisionReference { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public Guid ActorAccountId { get; init; }
    public byte[] RowVersion { get; set; } = [];
}
