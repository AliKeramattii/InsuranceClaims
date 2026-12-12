using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Ntf.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InsuranceClaims.Modules.Ntf;

/// <summary>
/// Composition entry point of the module that owns notifications, delivery state and retries.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// The SMS provider is chosen by the host; until one is registered, sending reports
/// <see cref="NotificationOutcome.NotConfigured"/> and sends nothing.
/// </summary>
public static class NtfModule
{
    public static IServiceCollection AddNtfModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<ISmsGateway, UnconfiguredSmsGateway>();
        services.TryAddScoped<INotificationSender, NotificationSender>();
        return services;
    }
}
