using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org.Api;

internal static partial class RelationshipEndpoints
{
    internal static Task<IResult> ListForBrokerageAsync(int? offset, int? limit, HttpContext http, ICurrentTenant tenant,
        OrgDbContext database, IDisclosureAudit audit, CancellationToken cancellationToken)
    {
        TenantContext actor = tenant.Context!;
        return ListAsync(actor.AccountId, actor.OrganizationId, actor.TenantId, true,
            offset, limit, http, database, audit, cancellationToken);
    }

    internal static Task<IResult> ListForInsurerAsync(int? offset, int? limit, HttpContext http, ICurrentInsurer currentInsurer,
        OrgDbContext database, IDisclosureAudit audit, CancellationToken cancellationToken)
    {
        InsurerContext actor = currentInsurer.Context!;
        return ListAsync(actor.AccountId, actor.OrganizationId, null, false,
            offset, limit, http, database, audit, cancellationToken);
    }

    private static async Task<IResult> ListAsync(Guid accountId, Guid organizationId, Guid? tenantId, bool isBrokerage,
        int? offset, int? limit, HttpContext http, OrgDbContext database, IDisclosureAudit audit,
        CancellationToken cancellationToken)
    {
        int skip = offset ?? 0;
        int take = limit ?? 50;
        if (take is < 1 or > 100 || skip < 0 || skip > int.MaxValue - take)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["page"] = ["Invalid offset or limit."] });
        }

        var records = await (
            from relation in database.OrganizationRelationships
            where (isBrokerage ? relation.BrokerageOrganizationId : relation.InsurerOrganizationId) == organizationId
            join counterparty in database.Organizations
                on (isBrokerage ? relation.InsurerOrganizationId : relation.BrokerageOrganizationId)
                equals counterparty.OrganizationId
            orderby counterparty.DisplayName, relation.OrganizationRelationshipId
            select new
            {
                relationshipId = relation.OrganizationRelationshipId,
                counterpartyOrganizationId = counterparty.OrganizationId,
                counterpartyName = counterparty.DisplayName,
                relation.ProposalVersionId,
                recordedState = relation.RelationshipState,
                relation.EffectiveFrom,
                relation.EffectiveUntil,
                relation.RowVersion,
                brokerageDecision = database.RelationshipApprovals
                    .Where(approval => approval.RelationshipId == relation.OrganizationRelationshipId
                        && approval.ProposalVersionId == relation.ProposalVersionId && approval.ApprovalSide == "Brokerage")
                    .Select(approval => approval.ApprovalOutcome).FirstOrDefault(),
                insurerDecision = database.RelationshipApprovals
                    .Where(approval => approval.RelationshipId == relation.OrganizationRelationshipId
                        && approval.ProposalVersionId == relation.ProposalVersionId && approval.ApprovalSide == "Insurer")
                    .Select(approval => approval.ApprovalOutcome).FirstOrDefault(),
            }).Skip(skip).Take(take + 1).ToListAsync(cancellationToken);

        await audit.RecordDisclosureAsync(new AuditEffect(TenantOperations.ReadRelationships.Code, accountId, tenantId,
            organizationId, "Organization", organizationId) { AuditKind = "SensitiveAccess" }, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        IAuthorizationRequirement approve = isBrokerage
            ? new TenantPermissionRequirement(TenantOperations.ApproveRelationships)
            : new InsurerPermissionRequirement(TenantOperations.ApproveRelationships, false);
        bool canApprove = (await http.RequestServices.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(http.User, http, [approve])).Succeeded;
        var items = records.Take(take).Select(x => new
        {
            x.relationshipId, x.counterpartyOrganizationId, x.counterpartyName, x.ProposalVersionId, x.recordedState,
            x.EffectiveFrom, x.EffectiveUntil, x.brokerageDecision, x.insurerDecision, version = VersionOf(x.RowVersion),
        });
        return Results.Ok(new { items, canApprove, nextOffset = records.Count > take ? (int?)(skip + take) : null });
    }
}
