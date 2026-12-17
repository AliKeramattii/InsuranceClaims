using System.Data.Common;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal sealed class SessionReadinessCheck(IServiceProvider services, OtpCodes otp, PhoneProtector phones) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        try
        {
            var database = services.GetRequiredService<IamDbContext>();
            await database.ReferenceSessions.AnyAsync(cancellationToken);
            return otp.IsConfigured && phones.IsConfigured
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Degraded("Authentication keys are unavailable.");
        }
        catch (Exception failure) when (failure is DbException or ArgumentException or InvalidOperationException)
        {
            return HealthCheckResult.Unhealthy();
        }
    }
}
