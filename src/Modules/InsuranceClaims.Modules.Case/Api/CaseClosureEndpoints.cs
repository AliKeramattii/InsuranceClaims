using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;

namespace InsuranceClaims.Modules.Case.Api;

internal static partial class CaseEndpoints
{
    private static async Task<IResult> GetClosureReadinessAsync(Guid caseId, HttpContext http, ICaseDirectory cases,
        IEnumerable<ICaseClosureCheck> checks, ICurrentTenant tenant, IDisclosureAudit audit,
        CancellationToken cancellationToken)
    {
        CaseStatus? parent = await cases.FindAsync(caseId, cancellationToken);
        if (parent is null)
        {
            return Unavailable();
        }

        List<string> blockers = [];
        if (parent.State != Open)
        {
            blockers.Add("case_not_open");
        }
        foreach (ICaseClosureCheck check in checks)
        {
            blockers.AddRange(await check.ListBlockersAsync(caseId, cancellationToken));
        }

        blockers.Add("objection_status_unverified");
        blockers.Add("closure_evidence_unavailable");
        TenantContext actor = Required(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect("Case.ReadClosureReadiness", actor.AccountId,
            actor.TenantId, actor.OrganizationId, ResourceKind, caseId)
        {
            AuditKind = "SensitiveAccess",
        }, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { blockers });
    }
}
