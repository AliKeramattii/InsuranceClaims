using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Api;

internal static class PaymentDiscrepancyQueueEndpoints
{
    private const int PageLimit = 100;

    internal static void Map(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGroup("/api/claims").RequireTenantContext()
            .MapGet("payment-discrepancies", ListAsync)
            .WithName("ListOpenPaymentDiscrepancies")
            .RequirePermission(TenantOperations.ReadCase)
            .RequirePermission(TenantOperations.ReadClaimFinancials);

    private static async Task<IResult> ListAsync(int? offset, int? limit, HttpContext http, ClmDbContext database,
        ICurrentTenant tenant, IDisclosureAudit audit, CancellationToken token)
    {
        int skip = offset ?? 0;
        int take = limit ?? 50;
        if (take is < 1 or > PageLimit || skip < 0 || skip > int.MaxValue - take)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["page"] = ["Invalid offset or limit."] });
        }

        var records = await database.OpenDiscrepancies()
            .OrderBy(x => x.ReportedAt).ThenBy(x => x.DiscrepancyId)
            .Select(x => new { x.DiscrepancyId, x.CaseId, x.RequestId, x.PaymentId, x.PaymentVersionNumber, x.ReportedAt })
            .Skip(skip).Take(take + 1).ToListAsync(token);
        TenantContext actor = tenant.Context!;
        await audit.RecordDisclosureAsync(new AuditEffect("ClaimFinance.ReadDiscrepancyQueue", actor.AccountId, actor.TenantId,
            actor.OrganizationId, "Organization", actor.OrganizationId) { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items = records.Take(take), nextOffset = records.Count > take ? (int?)(skip + take) : null });
    }
}
