using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Api;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Tenancy;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InsuranceClaims.Modules.Org;

/// <summary>
/// Composition entry point of the module that owns organizations, tenants, memberships and delegation.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class OrgModule
{
    public static IServiceCollection AddOrgModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<OrgDbContext>(OrgDbContext.TablePrefix);
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<TenantContextAccessor>();
        services.AddScoped<ICurrentTenant>(provider => provider.GetRequiredService<TenantContextAccessor>());
        services.AddScoped<ITenantDomainDirectory, TenantDomainDirectory>();
        services.AddScoped<IBrokerageActivity, BrokerageActivity>();
        services.AddScoped<INotificationAudience, NotificationAudience>();
        services.AddScoped<InsurerContextAccessor>();
        services.AddScoped<ICurrentInsurer>(provider => provider.GetRequiredService<InsurerContextAccessor>());
        services.AddScoped<StaffMembershipDirectory>();
        services.AddScoped<IStaffMembershipDirectory>(provider => provider.GetRequiredService<StaffMembershipDirectory>());
        services.AddScoped<IBrokerageTenantDirectory>(provider => provider.GetRequiredService<StaffMembershipDirectory>());
        services.AddScoped<IFirstBrokerage, FirstBrokerage>();
        services.AddScoped<MembershipAuthorityReader>();
        services.AddScoped<IAssessorEligibility, AssessorEligibility>();
        services.AddScoped<IOrganizationRelationshipAuthority, OrganizationRelationshipAuthority>();
        services.AddScoped<IAuthorizationHandler, TenantPermissionHandler>();
        services.AddScoped<IAuthorizationHandler, InsurerPermissionHandler>();
        services.AddScoped<IAuthorizationHandler, DelegationAuthorization>();
        services.AddAuthorization(options =>
        {
            options.AddPolicy(DelegationAuthorization.BrokeragePolicy, policy => policy.RequireAuthenticatedUser()
                .AddRequirements(new DelegationOrganizationRequirement(Insurer: false)));
            options.AddPolicy(DelegationAuthorization.InsurerPolicy, policy => policy.RequireAuthenticatedUser()
                .AddRequirements(new DelegationOrganizationRequirement(Insurer: true)));
        });
        return services;
    }

    public static IServiceCollection AddTenantDomainDeployment(this IServiceCollection services) =>
        services.AddScoped<ITenantDomainDeployment, TenantDomainDeployment>();

    /// <summary>Maps administration of members, domains and organizational relationships.</summary>
    public static IEndpointRouteBuilder MapOrgEndpoints(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        PlatformOrganizationEndpoints.Map(app);
        DelegationEndpoints.Map(app);
        MemberEndpoints.Map(app.MapGroup("/api/members").RequireTenantContext());
        MemberEndpoints.Map(app.MapGroup("/api/insurer/members"), insurer: true);
        var brokerage = app.MapGroup("/api/organization").RequireTenantContext();
        TenantDomainEndpoints.Map(brokerage.MapGroup("domains"));
        brokerage.MapGet("relationships", RelationshipEndpoints.ListForBrokerageAsync)
            .WithName("ListBrokerageRelationships").RequirePermission(TenantOperations.ReadRelationships);
        brokerage.MapPost("relationships/{relationshipId:guid}/approve", RelationshipEndpoints.ApproveForBrokerageAsync)
            .WithName("ApproveBrokerageRelationship").RequirePermission(TenantOperations.ApproveRelationships);
        app.MapGet("/api/insurer/organization-relationships", RelationshipEndpoints.ListForInsurerAsync)
            .WithName("ListInsurerRelationships").RequireInsurerPermission(TenantOperations.ReadRelationships);
        app.MapPost("/api/insurer/organization-relationships/{relationshipId:guid}/approve", RelationshipEndpoints.ApproveForInsurerAsync)
            .WithName("ApproveInsurerRelationship").RequireInsurerPermission(TenantOperations.ApproveRelationships);
        return app;
    }

    /// <summary>
    /// Applies the migrations of the tables this module owns. A null target means latest and
    /// "0" reverts them all. Modules this one depends on must be migrated first.
    /// </summary>
    public static Task MigrateOrgSchemaAsync(
        string connectionString,
        string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(
            OrgDbContext.Create(connectionString), targetMigration, cancellationToken);
}
