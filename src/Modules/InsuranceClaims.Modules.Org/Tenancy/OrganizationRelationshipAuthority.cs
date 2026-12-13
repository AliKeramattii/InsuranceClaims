using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal sealed class OrganizationRelationshipAuthority(OrgDbContext currentDatabase, TimeProvider clock)
    : IOrganizationRelationshipAuthority
{
    public async Task<IReadOnlyList<RelatedInsurer>> ListActiveInsurersAsync(
        Guid brokerageTenantId, CancellationToken cancellationToken) =>
        await ActiveRelationships(currentDatabase, brokerageTenantId, insurerOrganizationId: null, lockForOperation: false)
            .OrderBy(x => x.DisplayName).ThenBy(x => x.InsurerOrganizationId)
            .Select(x => new RelatedInsurer(x.InsurerOrganizationId, x.DisplayName))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<InsurerRelationshipAccess>> ListActiveRelationshipsForInsurerAsync(
        Guid insurerOrganizationId, CancellationToken cancellationToken) =>
        await ActiveRelationships(currentDatabase, brokerageTenantId: null, insurerOrganizationId, lockForOperation: false)
            .Select(x => new InsurerRelationshipAccess(x.BrokerageTenantId, x.RelationshipId, x.ProposalVersionId))
            .ToListAsync(cancellationToken);

    public async Task<OrganizationRelationshipEvidence?> LockActiveAsync(
        Guid brokerageTenantId, Guid insurerOrganizationId, DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The operation needs an active transaction.");
        await using OrgDbContext database = OrgDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        return await ActiveRelationships(database, brokerageTenantId, insurerOrganizationId, lockForOperation: true)
            .Select(x => new OrganizationRelationshipEvidence(x.RelationshipId, x.ProposalVersionId))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private IQueryable<ActiveRelationship> ActiveRelationships(
        OrgDbContext database, Guid? brokerageTenantId, Guid? insurerOrganizationId, bool lockForOperation)
    {
        DateTimeOffset now = clock.GetUtcNow();
        var organizations = lockForOperation
            ? database.Organizations.FromSqlRaw("SELECT * FROM dbo.Org_Organization WITH (HOLDLOCK)")
            : database.Organizations.AsNoTracking();
        var approvals = lockForOperation
            ? database.RelationshipApprovals.FromSqlRaw("SELECT * FROM dbo.Org_RelationshipApproval WITH (HOLDLOCK)")
            : database.RelationshipApprovals.AsNoTracking();
        var tenants = lockForOperation
            ? database.BrokerageTenants.FromSqlRaw("SELECT * FROM dbo.Org_BrokerageTenant WITH (HOLDLOCK)")
            : database.BrokerageTenants.AsNoTracking();
        var relationships = lockForOperation
            ? database.OrganizationRelationships.FromSqlRaw("SELECT * FROM dbo.Org_OrganizationRelationship WITH (HOLDLOCK)")
            : database.OrganizationRelationships.AsNoTracking();
        return
            from tenant in tenants
            join relationship in relationships
                on tenant.OrganizationId equals relationship.BrokerageOrganizationId
            join brokerage in organizations on relationship.BrokerageOrganizationId equals brokerage.OrganizationId
            join insurer in organizations on relationship.InsurerOrganizationId equals insurer.OrganizationId
            where (brokerageTenantId == null || tenant.TenantId == brokerageTenantId)
                && (insurerOrganizationId == null || insurer.OrganizationId == insurerOrganizationId)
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
            select new ActiveRelationship
            {
                BrokerageTenantId = tenant.TenantId,
                RelationshipId = relationship.OrganizationRelationshipId,
                ProposalVersionId = relationship.ProposalVersionId,
                InsurerOrganizationId = insurer.OrganizationId,
                DisplayName = insurer.DisplayName,
            };
    }

    private sealed class ActiveRelationship
    {
        public Guid BrokerageTenantId { get; init; }
        public Guid RelationshipId { get; init; }
        public Guid ProposalVersionId { get; init; }
        public Guid InsurerOrganizationId { get; init; }
        public required string DisplayName { get; init; }
    }
}
