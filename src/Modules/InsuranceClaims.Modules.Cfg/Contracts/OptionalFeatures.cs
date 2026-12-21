namespace InsuranceClaims.Modules.Cfg.Contracts;

/// <summary>Optional product features, resolved again at the time of each protected operation.</summary>
public interface IOptionalFeatures
{
    Task<bool> IsEnabledAsync(string feature, Guid organizationId, CancellationToken token);

    Task<bool> EnabledSinceAsync(string feature, Guid organizationId, DateTimeOffset since, CancellationToken token) =>
        Task.FromResult(false);
}

public interface IOptionalFeatureReadiness
{
    bool IsReady(string feature);
}
