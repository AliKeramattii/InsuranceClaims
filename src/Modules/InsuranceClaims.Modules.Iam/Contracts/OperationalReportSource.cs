namespace InsuranceClaims.Modules.Iam.Contracts;

public enum OperationalReportKind { Cases, Assessments, Referrals, Payments }

public enum OperationalReportAudience { Brokerage, Assessor, Insurer, Platform }

/// <summary>The report feature derives this scope from live authorization and resolves any platform filters.</summary>
public sealed record OperationalReportScope(OperationalReportAudience Audience, Guid? OwnerTenantId,
    Guid? InsurerOrganizationId, Guid? AssessorAccountId, DateTimeOffset AsOf);

/// <summary>The owner's least-privilege operational projection. Identifiers support stable paging.</summary>
public sealed class OperationalReportFact
{
    public Guid Id { get; init; }
    public Guid OwnerTenantId { get; init; }
    public Guid CaseId { get; init; }
    public Guid? RequestId { get; init; }
    public required string State { get; init; }
    public DateTimeOffset RecordedAt { get; init; }
    public DateOnly? PaymentDate { get; init; }
    public decimal? ValidAmountRials { get; init; }
}

/// <summary>Owner-supplied query that applies resource authorization before report filters and aggregation.</summary>
public interface IOperationalReportSource
{
    IReadOnlyList<string> States { get; }
    Task<IQueryable<OperationalReportFact>> QueryAsync(OperationalReportScope scope, CancellationToken token);
}
