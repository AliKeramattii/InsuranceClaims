using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Asm.Api;

internal static partial class AssessmentEndpoints
{
    private static async Task<IResult> ListProgressHistoryAsync(Guid caseId, Guid assignmentId, int? offset, int? limit,
        HttpContext http, AsmDbContext database, ICurrentTenant tenant, IDisclosureAudit audit,
        CancellationToken cancellationToken)
    {
        int skip = offset ?? 0;
        int count = limit ?? ListLimit;
        if (skip < 0 || count is < 1 or > ListLimit || skip > int.MaxValue - count)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["pagination"] = ["Offset must be non-negative and limit must be between 1 and 100."],
            });
        }

        if (!await database.Assignments.AnyAsync(x => x.CaseId == caseId && x.AssignmentId == assignmentId, cancellationToken))
        {
            return Unavailable();
        }

        var page = await database.AssignmentProgressChanges.AsNoTracking()
            .Where(x => x.CaseId == caseId && x.AssignmentId == assignmentId)
            .OrderBy(x => x.OccurredAt).ThenBy(x => x.ChangeId).Skip(skip).Take(count + 1)
            .Select(x => new { x.ChangeId, x.BeforeState, x.AfterState, x.Reason, x.ActorAccountId, x.OccurredAt })
            .ToListAsync(cancellationToken);

        TenantContext actor = Required(tenant);
        await audit.RecordDisclosureAsync(new AuditEffect("Assessment.ReadProgressHistory", actor.AccountId,
            actor.TenantId, actor.OrganizationId, AssignmentKind, assignmentId)
        {
            AuditKind = "SensitiveAccess",
        }, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items = page.Take(count), nextOffset = page.Count > count ? (int?)(skip + count) : null });
    }
}
