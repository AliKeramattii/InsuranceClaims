using System.Data.Common;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>Checks new registrations at their server timestamp, in the registration transaction.</summary>
public interface IRegistrationCatalog
{
    Task<RegistrationOptions> ReadAsync(Guid tenantId, DateTimeOffset at, DbTransaction transaction, CancellationToken token);

    Task<bool> AllowsAsync(Guid tenantId, string accident, string loss, DateTimeOffset at,
        DbTransaction transaction, CancellationToken token);
}

public sealed record RegistrationOptions(string[] AccidentKinds, string[] LossKinds);
