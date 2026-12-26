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
            .Select(x => new InsurerRelationshipAccess(x.BrokerageTenantId, x.RelationshipId, x.ProposalVersionId)
                { BrokerageName = x.BrokerageName })
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BrokerageRelationshipAccess>> ListActiveRelationshipsForBrokerageAsync(
        Guid brokerageTenantId, CancellationToken cancellationToken) =>
        await ActiveRelationships(currentDatabase, brokerageTenantId, insurerOrganizationId: null, lockForOperation: false)
            .Select(x => new BrokerageRelationshipAccess(x.InsurerOrganizationId, x.RelationshipId, x.ProposalVersionId))
            .ToListAsync(cancellationToken);

    public async Task<OrganizationRelationshipEvidence?> LockActiveAsync(
        Guid brokerageTenantId, Guid insurerOrganizationId, DbTransaction transaction,
        CancellationToken cancellationToken)
    {
        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The operation needs an active transaction.");
        await using OrgDbContext database = OrgDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        return await LockedEvidenceQuery(database, brokerageTenantId, insurerOrganizationId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    internal IQueryable<OrganizationRelationshipEvidence> LockedEvidenceQuery(
        OrgDbContext database, Guid brokerageTenantId, Guid insurerOrganizationId) =>
        ActiveRelationships(database, brokerageTenantId, insurerOrganizationId, lockForOperation: true)
            .Select(x => new OrganizationRelationshipEvidence(x.RelationshipId, x.ProposalVersionId) { InsurerName = x.DisplayName });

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
        var approved = approvals.Where(approval => approval.ApprovalOutcome == "Approved");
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
            where approved.Any(approval =>
                approval.RelationshipId == relationship.OrganizationRelationshipId
                && approval.ProposalVersionId == relationship.ProposalVersionId
                && approval.ApprovalSide == "Brokerage"
                && approval.DecidedAt <= relationship.EffectiveFrom)
            where approved.Any(approval =>
                approval.RelationshipId == relationship.OrganizationRelationshipId
                && approval.ProposalVersionId == relationship.ProposalVersionId
                && approval.ApprovalSide == "Insurer"
                && approval.DecidedAt <= relationship.EffectiveFrom)
            select new ActiveRelationship
            {
                BrokerageTenantId = tenant.TenantId,
                RelationshipId = relationship.OrganizationRelationshipId,
                ProposalVersionId = relationship.ProposalVersionId,
                InsurerOrganizationId = insurer.OrganizationId,
                DisplayName = insurer.DisplayName,
                BrokerageName = brokerage.DisplayName,
            };
    }

    private sealed class ActiveRelationship
    {
        public Guid BrokerageTenantId { get; init; }
        public Guid RelationshipId { get; init; }
        public Guid ProposalVersionId { get; init; }
        public Guid InsurerOrganizationId { get; init; }
        public required string DisplayName { get; init; }
        public required string BrokerageName { get; init; }
    }
}
