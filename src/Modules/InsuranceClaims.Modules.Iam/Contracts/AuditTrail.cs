using System.Data.Common;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>
/// Append-only audit evidence (docs/21-API_AUDIT_ARCHITECTURE.md). AUD implements it; it is declared
/// here because the modules that produce evidence may not depend on AUD. The entries have no field for
/// free text, so passwords, codes, tokens and case contents cannot be put in them.
/// </summary>
public interface IAuditTrail
{
    /// <summary>
    /// Class A: written on the connection and in the transaction of the effect it describes. If it
    /// throws, the caller must not commit, and then neither the effect nor the record exists.
    /// </summary>
    Task AppendAsync(DbTransaction transaction, AuditEffect effect, CancellationToken cancellationToken);

    /// <summary>Class C: an attempt that was refused and had no effect, recorded on its own.</summary>
    Task RecordRefusalAsync(AuditRefusal refusal, CancellationToken cancellationToken);
}

/// <summary>
/// Class B: that protected data is about to be shown. It is stored durably before this returns; if it
/// throws, the caller must not disclose anything.
/// </summary>
public interface IDisclosureAudit
{
    Task RecordDisclosureAsync(AuditEffect disclosure, CancellationToken cancellationToken);
}

/// <summary>Business activity for a resource the caller has already authorized in the current tenant.</summary>
public interface IResourceActivity
{
    Task<IReadOnlyList<ResourceActivity>> ReadAsync(
        string resourceKind, Guid resourceId, int offset, int limit, CancellationToken cancellationToken);
}

public sealed record ResourceActivity(string ActionCode, DateTimeOffset OccurredAt, string? ResourceVersion);

/// <summary>Something that happened. Identifiers and codes only.</summary>
/// <param name="ActionCode">What was done, for example Case.CreateDraft.</param>
/// <param name="ActorAccountId">Who really did it; null only when <c>ServiceActor</c> names what did.</param>
/// <param name="OwnerTenantId">The tenant it belongs to; null only for an effect outside any tenant.</param>
/// <param name="ActingOrganizationId">The organization the actor acted for.</param>
/// <param name="ResourceKind">The kind of thing affected.</param>
/// <param name="ResourceId">Its identifier.</param>
public sealed record AuditEffect(
    string ActionCode,
    Guid? ActorAccountId,
    Guid? OwnerTenantId,
    Guid? ActingOrganizationId,
    string ResourceKind,
    Guid ResourceId)
{
    public string AuditKind { get; init; } = "BusinessEffect";

    /// <summary>A code for the program that acted when no account did.</summary>
    public string? ServiceActor { get; init; }

    public string OutcomeCode { get; init; } = "Succeeded";

    /// <summary>The version of the resource after the effect.</summary>
    public string? ResourceVersion { get; init; }
}

/// <param name="ActionCode">What was attempted.</param>
/// <param name="OutcomeCode">Why it was refused, as far as it may be recorded.</param>
/// <param name="ActorAccountId">The account concerned, if it is known; never what the caller typed.</param>
public sealed record AuditRefusal(string ActionCode, string OutcomeCode, Guid? ActorAccountId);
