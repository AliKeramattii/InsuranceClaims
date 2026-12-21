using InsuranceClaims.Modules.Ntf.Api;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Ntf.Notifications;
using InsuranceClaims.Modules.Ntf.Persistence;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Routing;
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
        services.TryAddSingleton<IOptionalNotificationPolicy, UnconfiguredNotificationPolicy>();
        services.TryAddScoped<INotificationSender, NotificationSender>();
        services.AddModuleDbContext<NtfDbContext>(NtfDbContext.TablePrefix);
        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<NotificationInbox>();
        services.AddScoped<IInAppNotificationConsumer, InAppNotificationConsumer>();
        services.AddScoped<SmsDispatch>();
        services.AddHostedService<SmsWorker>();
        return services;
    }

    public static IEndpointRouteBuilder MapNtfEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        InAppNotificationEndpoints.Map(endpoints);
        return endpoints;
    }

    public static Task MigrateNtfSchemaAsync(
        string connectionString, string? targetMigration = null, CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(NtfDbContext.Create(connectionString), targetMigration, cancellationToken);
}
