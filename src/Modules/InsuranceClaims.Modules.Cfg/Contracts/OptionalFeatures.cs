namespace InsuranceClaims.Modules.Cfg.Contracts;

/// <summary>Optional product features, resolved again at the time of each protected operation.</summary>
public interface IOptionalFeatures
{
    Task<bool> IsEnabledAsync(string feature, Guid organizationId, CancellationToken token);
}

public interface IOptionalFeatureReadiness
{
    bool IsReady(string feature);
}
