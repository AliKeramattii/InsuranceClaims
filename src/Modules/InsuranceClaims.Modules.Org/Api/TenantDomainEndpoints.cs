using System.Buffers.Text;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Org.Api;

internal static class TenantDomainEndpoints
{
    private const string ResourceKind = "TenantDomain";
    private const string RegisterAction = "TenantDomain.Register";
    private const string ActivateAction = "TenantDomain.Activate";

    internal static void Map(RouteGroupBuilder domains)
    {
        domains.MapGet("", ListAsync).WithName("ListTenantDomains").RequirePermission(TenantOperations.ReadDomains);
        domains.MapGet("{domainId:guid}", GetAsync).WithName("GetTenantDomain").RequirePermission(TenantOperations.ReadDomains);
        domains.MapPost("", RegisterAsync).WithName("RegisterTenantDomain").RequirePermission(TenantOperations.ManageDomains);
        domains.MapPost("{domainId:guid}/activate", ActivateAsync).WithName("ActivateTenantDomain")
            .RequirePermission(TenantOperations.ManageDomains);
        domains.MapPost("{domainId:guid}/deactivate", DeactivateAsync).WithName("DeactivateTenantDomain")
            .RequirePermission(TenantOperations.ManageDomains);
    }

    private static async Task<IResult> ListAsync(int? offset, int? limit, HttpContext http, ICurrentTenant tenant,
        OrgDbContext database, IDisclosureAudit audit, CancellationToken token)
    {
        int skip = offset ?? 0;
        int take = limit ?? 50;
        if (take is < 1 or > 100 || skip < 0 || skip > int.MaxValue - take)
        {
            return new ApiProblem(StatusCodes.Status400BadRequest, "invalid_pagination");
        }

        TenantContext actor = tenant.Context!;
        List<TenantDomain> domains = await database.TenantDomains.AsNoTracking().Where(x => x.TenantId == actor.TenantId)
            .OrderBy(x => x.Hostname).Skip(skip).Take(take + 1).ToListAsync(token);
        await audit.RecordDisclosureAsync(new AuditEffect(TenantOperations.ReadDomains.Code, actor.AccountId,
            actor.TenantId, actor.OrganizationId, "Organization", actor.OrganizationId)
        {
            AuditKind = "SensitiveAccess",
        }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new DomainPage(domains.Take(take).Select(Describe).ToArray(),
            domains.Count > take ? skip + take : null));
    }

    private static async Task<IResult> GetAsync(Guid domainId, HttpContext http, ICurrentTenant tenant,
        OrgDbContext database, IDisclosureAudit audit, CancellationToken token)
    {
        TenantContext actor = tenant.Context!;
        TenantDomain? domain = await database.TenantDomains.AsNoTracking()
            .SingleOrDefaultAsync(x => x.TenantId == actor.TenantId && x.DomainId == domainId, token);
        if (domain is null)
        {
            return UnavailableResource();
        }

        DomainResponse response = Describe(domain);
        await audit.RecordDisclosureAsync(new AuditEffect(TenantOperations.ReadDomains.Code, actor.AccountId,
            actor.TenantId, actor.OrganizationId, ResourceKind, domain.DomainId)
        {
            AuditKind = "SensitiveAccess",
            ResourceVersion = response.Version,
        }, token);
        SetResponseHeaders(http, response);
        return Results.Ok(response);
    }

    private static async Task<IResult> RegisterAsync(RegisterDomain request, HttpContext http, ICurrentTenant tenant,
        OrgDbContext database, ITenantDomainReservations reservations, IAuditTrail audit, CancellationToken token)
    {
        if (request.Hostname is not { Length: > 0 and <= 254 } name
            || TenantHostname.Normalize(name) is not string canonical || !canonical.Contains('.'))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["hostname"] = ["A fully qualified DNS name is required."],
            });
        }

        TenantContext actor = tenant.Context!;
        if (reservations.IsReserved(canonical))
        {
            return await RefuseRegistrationAsync(actor, audit, token);
        }

        var domain = new TenantDomain(canonical, actor.TenantId, isActive: false);
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        database.TenantDomains.Add(domain);
        try
        {
            await database.SaveChangesAsync(token);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            await transaction.RollbackAsync(token);
            return await RefuseRegistrationAsync(actor, audit, token);
        }

        DomainResponse response = Describe(domain);
        await audit.AppendAsync(transaction.GetDbTransaction(), Change(RegisterAction, actor, response), token);
        await transaction.CommitAsync(token);
        SetResponseHeaders(http, response);
        return Results.Created($"/api/organization/domains/{domain.DomainId:D}", response);
    }

    private static async Task<IResult> RefuseRegistrationAsync(TenantContext actor, IAuditTrail audit, CancellationToken token)
    {
        await audit.RecordRefusalAsync(new AuditRefusal(RegisterAction, "DomainUnavailable", actor.AccountId), token);
        return new ApiProblem(StatusCodes.Status409Conflict, "domain_unavailable");
    }

    private static Task<IResult> ActivateAsync(Guid domainId, HttpContext http, ICurrentTenant tenant,
        OrgDbContext database, IAuditTrail audit, CancellationToken token) =>
        ChangeAsync(domainId, activate: true, http, tenant.Context!, database, audit, token);

    private static Task<IResult> DeactivateAsync(Guid domainId, HttpContext http, ICurrentTenant tenant,
        OrgDbContext database, IAuditTrail audit, CancellationToken token) =>
        ChangeAsync(domainId, activate: false, http, tenant.Context!, database, audit, token);

    private static async Task<IResult> ChangeAsync(Guid domainId, bool activate, HttpContext http, TenantContext actor,
        OrgDbContext database, IAuditTrail audit, CancellationToken token)
    {
        TenantDomain? domain = await database.TenantDomains
            .SingleOrDefaultAsync(x => x.TenantId == actor.TenantId && x.DomainId == domainId, token);
        if (domain is null)
        {
            return UnavailableResource();
        }

        var condition = http.Request.Headers.IfMatch;
        if (condition.Count == 0)
        {
            return new ApiProblem(StatusCodes.Status428PreconditionRequired);
        }

        DomainResponse response = Describe(domain);
        if (condition.Count != 1 || !string.Equals(condition[0], Tag(response), StringComparison.Ordinal))
        {
            return new ApiProblem(StatusCodes.Status412PreconditionFailed);
        }

        if (activate)
        {
            // ADR-257 establishes routing but no method of verifying control of a registered name.
            await audit.RecordRefusalAsync(new AuditRefusal(ActivateAction, "OwnershipVerificationUnavailable", actor.AccountId), token);
            return new ApiProblem(StatusCodes.Status409Conflict, "domain_ownership_verification_unavailable");
        }

        if (domain.IsActive)
        {
            await using var transaction = await database.Database.BeginTransactionAsync(token);
            domain.Deactivate();
            try
            {
                await database.SaveChangesAsync(token);
            }
            catch (DbUpdateConcurrencyException)
            {
                return new ApiProblem(StatusCodes.Status412PreconditionFailed);
            }

            response = Describe(domain);
            await audit.AppendAsync(transaction.GetDbTransaction(), Change("TenantDomain.Deactivate", actor, response), token);
            await transaction.CommitAsync(token);
        }

        SetResponseHeaders(http, response);
        return Results.Ok(response);
    }

    private static AuditEffect Change(string action, TenantContext actor, DomainResponse domain) =>
        new(action, actor.AccountId, actor.TenantId, actor.OrganizationId, ResourceKind, domain.DomainId)
        {
            AuditKind = "SecurityAdministration",
            ResourceVersion = domain.Version,
        };

    private static DomainResponse Describe(TenantDomain domain) =>
        new(domain.DomainId, domain.Hostname, domain.IsActive, Base64Url.EncodeToString(domain.RowVersion));

    private static string Tag(DomainResponse domain) => $"\"{domain.Version}\"";

    private static void SetResponseHeaders(HttpContext http, DomainResponse response)
    {
        http.Response.Headers.ETag = Tag(response);
        http.Response.Headers.CacheControl = "no-store";
    }

    private static ApiProblem UnavailableResource() => new(StatusCodes.Status404NotFound, "resource_unavailable");

    private sealed record RegisterDomain(string? Hostname);
    private sealed record DomainResponse(Guid DomainId, string Hostname, bool IsActive, string Version);
    private sealed record DomainPage(DomainResponse[] Items, int? NextOffset);
}
