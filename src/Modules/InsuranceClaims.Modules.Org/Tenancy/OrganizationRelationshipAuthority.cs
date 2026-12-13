using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal sealed class OrganizationRelationshipAuthority(TimeProvider clock) : IOrganizationRelationshipAuthority
{
    public async Task<OrganizationRelationshipEvidence?> LockActiveAsync(
        Guid brokerageTenantId, Guid insurerOrganizationId, DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The operation needs an active transaction.");
        await using OrgDbContext database = OrgDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();

        var organizations = database.Organizations.FromSqlRaw("SELECT * FROM dbo.Org_Organization WITH (HOLDLOCK)");
        var approvals = database.RelationshipApprovals.FromSqlRaw("SELECT * FROM dbo.Org_RelationshipApproval WITH (HOLDLOCK)");
        return await (
            from tenant in database.BrokerageTenants.FromSqlRaw("SELECT * FROM dbo.Org_BrokerageTenant WITH (HOLDLOCK)")
            join relationship in database.OrganizationRelationships
                .FromSqlRaw("SELECT * FROM dbo.Org_OrganizationRelationship WITH (HOLDLOCK)")
                on tenant.OrganizationId equals relationship.BrokerageOrganizationId
            join brokerage in organizations on relationship.BrokerageOrganizationId equals brokerage.OrganizationId
            join insurer in organizations on relationship.InsurerOrganizationId equals insurer.OrganizationId
            where tenant.TenantId == brokerageTenantId && insurer.OrganizationId == insurerOrganizationId
                && brokerage.AccessState == "Active" && insurer.AccessState == "Active"
                && relationship.RelationshipState == "Active"
                && relationship.EffectiveFrom <= now
                && (relationship.EffectiveUntil == null || now < relationship.EffectiveUntil)
            let confirmed = approvals.Where(approval =>
                approval.RelationshipId == relationship.OrganizationRelationshipId
                && approval.ProposalVersionId == relationship.ProposalVersionId
                && approval.ApprovalOutcome == "Approved"
                && approval.DecidedAt <= relationship.EffectiveFrom)
            where confirmed.Any(approval => approval.ApprovalSide == "Brokerage")
                && confirmed.Any(approval => approval.ApprovalSide == "Insurer")
            select new OrganizationRelationshipEvidence(
                relationship.OrganizationRelationshipId, relationship.ProposalVersionId))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
