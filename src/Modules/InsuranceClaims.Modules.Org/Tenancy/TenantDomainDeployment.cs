using System.Buffers.Text;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal sealed class TenantDomainDeployment(OrgDbContext database, ITenantDomainReservations reservations, IAuditTrail audit)
    : ITenantDomainDeployment
{
    public async Task<TenantDomainRegistration?> InspectAsync(Guid tenantId, string hostname, CancellationToken token)
    {
        TenantDomain? domain = await DomainFor(tenantId, hostname).AsNoTracking().SingleOrDefaultAsync(token);
        return domain is null ? null : Describe(domain);
    }

    public Task<TenantDomainRegistration?> RegisterAsync(Guid tenantId, string hostname, string operatorId, CancellationToken token) =>
        ApplyAsync(tenantId, hostname, operatorId, null, null, token);

    public Task<TenantDomainRegistration?> ActivateAsync(Guid tenantId, string hostname, string approvedVersion,
        Guid approvalId, string operatorId, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(approvedVersion);
        if (approvalId == Guid.Empty)
        {
            throw new ArgumentException("A deployment approval identifier is required.", nameof(approvalId));
        }

        return ApplyAsync(tenantId, hostname, operatorId, approvedVersion, approvalId, token);
    }

    private async Task<TenantDomainRegistration?> ApplyAsync(Guid tenantId, string hostname, string operatorId,
        string? approvedVersion, Guid? approvalId, CancellationToken token)
    {
        if (TenantHostname.Normalize(hostname) is not string canonical || !canonical.Contains('.') || reservations.IsReserved(canonical))
        {
            return null;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, token);
        var owner = await (from tenant in database.BrokerageTenants
                           join organization in database.Organizations on tenant.OrganizationId equals organization.OrganizationId
                           where tenant.TenantId == tenantId && organization.AccessState == "Active"
                           select new { organization.OrganizationId }).SingleOrDefaultAsync(token);
        if (owner is null)
        {
            return null;
        }

        TenantDomain domain;
        string action;
        if (approvalId.HasValue)
        {
            TenantDomain? existing = await DomainFor(tenantId, canonical).SingleOrDefaultAsync(token);
            if (existing is null || existing.IsActive || VersionOf(existing) != approvedVersion)
            {
                return null;
            }
            domain = existing;
            domain.Activate();
            action = "TenantDomain.Activate";
        }
        else
        {
            domain = new TenantDomain(canonical, tenantId, isActive: false);
            database.Add(domain);
            action = "TenantDomain.Register";
        }

        try
        {
            await database.SaveChangesAsync(token);
        }
        catch (DbUpdateConcurrencyException)
        {
            return null;
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return null;
        }

        TenantDomainRegistration result = Describe(domain);
        await audit.AppendAsync(transaction.GetDbTransaction(),
            new AuditEffect(action, null, tenantId, owner.OrganizationId, "TenantDomain", result.DomainId)
            {
                AuditKind = "SecurityAdministration",
                ServiceActor = operatorId,
                OutcomeCode = approvalId?.ToString("N") ?? "Registered",
                ResourceVersion = result.Version,
            }, token);
        await transaction.CommitAsync(token);
        return result;
    }

    private IQueryable<TenantDomain> DomainFor(Guid tenantId, string hostname) =>
        database.TenantDomains.Where(x => x.TenantId == tenantId && x.Hostname == hostname);

    private static TenantDomainRegistration Describe(TenantDomain domain) =>
        new(domain.DomainId, domain.Hostname, domain.IsActive, VersionOf(domain));

    private static string VersionOf(TenantDomain domain) => Base64Url.EncodeToString(domain.RowVersion);
}
