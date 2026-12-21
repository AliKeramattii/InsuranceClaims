using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Rpt.Contracts;

namespace InsuranceClaims.Host;

internal sealed class ReportFeatures(IOptionalFeatures features) : IReportFeatures
{
    public Task<bool> EnabledAsync(string feature, Guid organizationId, CancellationToken token) =>
        features.IsEnabledAsync(feature, organizationId, token);
}
