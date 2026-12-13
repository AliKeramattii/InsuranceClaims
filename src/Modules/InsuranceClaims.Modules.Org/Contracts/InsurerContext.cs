namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>The insurer workspace established from the authenticated session by the backend.</summary>
public sealed record InsurerContext(Guid AccountId, Guid MembershipId, Guid OrganizationId);

/// <summary>Available only after an insurer endpoint authorizes the current membership.</summary>
public interface ICurrentInsurer
{
    InsurerContext? Context { get; }
}
