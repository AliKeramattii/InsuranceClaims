using System.Buffers.Text;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Org.Api;

internal static class TenantDomainEndpoints
{
    private const string ResourceKind = "TenantDomain";

    internal static void Map(RouteGroupBuilder domains)
    {
        domains.MapGet("", ListAsync).WithName("ListTenantDomains").RequirePermission(TenantOperations.ReadDomains);
        domains.MapGet("{domainId:guid}", GetAsync).WithName("GetTenantDomain").RequirePermission(TenantOperations.ReadDomains);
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
        OrgDbContext database, IDisclosureAudit audit, IAuthorizationService authorization, CancellationToken token)
    {
        TenantContext actor = tenant.Context!;
        TenantDomain? domain = await database.TenantDomains.AsNoTracking()
            .SingleOrDefaultAsync(x => x.TenantId == actor.TenantId && x.DomainId == domainId, token);
        if (domain is null)
        {
            return UnavailableResource();
        }

        bool canDeactivate = domain.IsActive && (await authorization.AuthorizeAsync(http.User, http,
            [new TenantPermissionRequirement(TenantOperations.ManageDomains)])).Succeeded;
        DomainResponse response = Describe(domain) with { CanDeactivate = canDeactivate };
        await audit.RecordDisclosureAsync(new AuditEffect(TenantOperations.ReadDomains.Code, actor.AccountId,
            actor.TenantId, actor.OrganizationId, ResourceKind, domain.DomainId)
        {
            AuditKind = "SensitiveAccess",
            ResourceVersion = response.Version,
        }, token);
        SetResponseHeaders(http, response);
        return Results.Ok(response);
    }

    private static async Task<IResult> DeactivateAsync(Guid domainId, HttpContext http, ICurrentTenant tenant,
        OrgDbContext database, IAuditTrail audit, CancellationToken token)
    {
        TenantContext actor = tenant.Context!;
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

    private sealed record DomainResponse(Guid DomainId, string Hostname, bool IsActive, string Version, bool CanDeactivate = false);
    private sealed record DomainPage(DomainResponse[] Items, int? NextOffset);
}
