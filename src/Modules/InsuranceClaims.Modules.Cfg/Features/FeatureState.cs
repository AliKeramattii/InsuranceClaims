using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Cfg.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Cfg.Features;

internal sealed class PendingFeatureReadiness : IOptionalFeatureReadiness
{
    // The feature packages must provide evidence-backed readiness before any of these can run.
    public bool IsReady(string feature) => false;
}

internal sealed class FeatureState(CfgDbContext database, IOptionalFeatureReadiness readiness) : IOptionalFeatures
{
    public async Task<bool> IsEnabledAsync(string feature, Guid organizationId, CancellationToken token)
    {
        if (!PlatformFeatureActions.IsFeature(feature) || !readiness.IsReady(feature)) return false;
        var local = await LatestAsync(database, organizationId, feature, token);
        var platform = local?.Enabled is null ? await LatestAsync(database, Guid.Empty, feature, token) : null;
        return Effective(ready: true, local?.Enabled, platform?.Enabled);
    }

    internal static bool Effective(bool ready, bool? local, bool? platform) => ready && (local ?? platform ?? false);

    public async Task<bool> EnabledSinceAsync(string feature, Guid organizationId, DateTimeOffset since, CancellationToken token)
    {
        if (!PlatformFeatureActions.IsFeature(feature) || !readiness.IsReady(feature)) return false;
        var local = await LatestAsync(database, organizationId, feature, token);
        if (local != null && local.EffectiveAt > since) return false;
        if (local?.Enabled is bool value) return value;
        var platform = await LatestAsync(database, Guid.Empty, feature, token);
        return platform is { Enabled: true } && platform.EffectiveAt <= since;
    }

    internal static Task<FeatureRevision?> LatestAsync(CfgDbContext database, Guid scope, string feature, CancellationToken token) =>
        database.FeatureRevisions.AsNoTracking().Where(x => x.ScopeId == scope && x.Feature == feature)
            .OrderByDescending(x => x.Revision).FirstOrDefaultAsync(token);
}
