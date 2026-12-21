using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;

namespace InsuranceClaims.Host.Messaging;

internal sealed class OptionalNotificationPolicy(IOptionalFeatures features) : IOptionalNotificationPolicy
{
    public Task<bool> AllowEventAsync(Guid organizationId, DateTimeOffset createdAt, CancellationToken token) =>
        features.EnabledSinceAsync(PlatformFeatureActions.SmsNotifications, organizationId, createdAt, token);

    public Task<bool> IsSmsEnabledAsync(Guid organizationId, CancellationToken token) =>
        features.IsEnabledAsync(PlatformFeatureActions.SmsNotifications, organizationId, token);
}
