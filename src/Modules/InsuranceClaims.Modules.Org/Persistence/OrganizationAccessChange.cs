namespace InsuranceClaims.Modules.Org.Persistence;

internal sealed class OrganizationAccessChange
{
    public Guid OrganizationId { get; init; }
    public Guid ChangeId { get; init; }
    public Guid DecisionReference { get; init; }
    public Guid ActorAccountId { get; init; }
    public required string AccessState { get; init; }
    public required string SuspensionKind { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public required byte[] OrganizationVersion { get; init; }
}
