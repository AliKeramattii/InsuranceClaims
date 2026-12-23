using InsuranceClaims.Client.Auth;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Client;

/// <summary>The services of the interface, used by the browser and by the component tests.</summary>
public static class ClientServices
{
    public static IServiceCollection AddInsuranceClaimsClient(this IServiceCollection services)
    {
        services.AddScoped<AuthApi>();
        services.AddScoped<Portal.PortalApi>();
        services.AddScoped<InsuranceClaims.Client.Admin.AdminApi>();
        services.AddScoped<InsuranceClaims.Client.Cases.CaseApi>();
        services.AddScoped<InsuranceClaims.Client.Assessments.AssessmentApi>();
        services.AddScoped<InsuranceClaims.Client.Claims.ClaimApi>();
        services.AddScoped<InsuranceClaims.Client.Review.CaseReviewApi>();
        services.AddScoped<InsuranceClaims.Client.Cases.AttachmentApi>();
        services.AddScoped<InsuranceClaims.Client.Cases.SummaryApi>();
        services.AddScoped<InsuranceClaims.Client.Members.MemberApi>();
        services.AddSingleton<InsuranceClaims.Client.Cases.TimeZoneService>();
        services.AddScoped<SessionAuthenticationStateProvider>();
        services.AddScoped<SessionAccess>();
        services.AddScoped<AuthenticationStateProvider>(
            provider => provider.GetRequiredService<SessionAuthenticationStateProvider>());
        return services;
    }
}
