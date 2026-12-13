using InsuranceClaims.Modules.Clm.Api;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Tenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlOrganizationRelationshipTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RelationshipAuthorityRequiresBothApprovalsAndBothOrganizationsActive()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker brokerage = await work.AddBrokerAsync();
        Broker anotherBrokerage = await work.AddBrokerAsync();
        Organization insurer = await work.AddOrganizationAsync("InsuranceCompany");
        Account employee = await work.AddAccountAsync();
        Membership member = new()
        {
            MembershipId = Guid.NewGuid(),
            OrganizationId = insurer.OrganizationId,
            AccountId = employee.AccountId,
            MembershipState = "Active",
            EffectiveFrom = Now,
        };
        OrganizationRelationship relationship = NewRelationship(brokerage, insurer);
        work.Org.AddRange(member, relationship, NewApproval(relationship, brokerage.MembershipId, "Brokerage"));
        await work.Org.SaveChangesAsync(Cancel);

        OrganizationRelationshipAuthority authority = new(work.Org, TimeProvider.System);
        Assert.Null(await authority.LockActiveAsync(brokerage.TenantId, insurer.OrganizationId, work.Transaction, Cancel));
        Assert.Empty(await authority.ListActiveInsurersAsync(brokerage.TenantId, Cancel));
        Assert.Empty(await authority.ListActiveRelationshipsForInsurerAsync(insurer.OrganizationId, Cancel));

        work.Org.Add(NewApproval(relationship, member.MembershipId, "Insurer"));
        await work.Org.SaveChangesAsync(Cancel);
        OrganizationRelationshipEvidence expected = new(relationship.OrganizationRelationshipId, relationship.ProposalVersionId);
        Assert.Equal(expected, await authority.LockActiveAsync(
            brokerage.TenantId, insurer.OrganizationId, work.Transaction, Cancel));
        Assert.Equal(new RelatedInsurer(insurer.OrganizationId, insurer.DisplayName),
            Assert.Single(await authority.ListActiveInsurersAsync(brokerage.TenantId, Cancel)));
        Assert.Equal(new InsurerRelationshipAccess(brokerage.TenantId, expected.RelationshipId, expected.ProposalVersionId),
            Assert.Single(await authority.ListActiveRelationshipsForInsurerAsync(insurer.OrganizationId, Cancel)));
        Assert.Null(await authority.LockActiveAsync(anotherBrokerage.TenantId, insurer.OrganizationId, work.Transaction, Cancel));
        Assert.Empty(await authority.ListActiveInsurersAsync(anotherBrokerage.TenantId, Cancel));

        ClmDbContext claims = await work.EnlistAsync(ClmDbContext.Create(work.Connection, work.Tenant));
        Guid visible = await AddReferralAsync(work, claims, brokerage, insurer.OrganizationId, expected);
        // A referral tied to another owner's case must stay hidden even with a matching insurer and approval IDs.
        await AddReferralAsync(work, claims, anotherBrokerage, insurer.OrganizationId, expected);
        var current = await authority.ListActiveRelationshipsForInsurerAsync(insurer.OrganizationId, Cancel);
        Assert.Equal(visible, Assert.Single(await InsurerReferralEndpoints.Visible(claims, insurer.OrganizationId, current)
            .Select(x => x.ReferralId).ToListAsync(Cancel)));

        insurer.AccessState = "Suspended";
        insurer.SuspensionKind = "Commercial";
        await work.Org.SaveChangesAsync(Cancel);
        Assert.Null(await authority.LockActiveAsync(brokerage.TenantId, insurer.OrganizationId, work.Transaction, Cancel));
        Assert.Empty(await authority.ListActiveInsurersAsync(brokerage.TenantId, Cancel));
        Assert.Empty(await authority.ListActiveRelationshipsForInsurerAsync(insurer.OrganizationId, Cancel));
        Assert.Empty(await InsurerReferralEndpoints.Visible(claims, insurer.OrganizationId, []).ToListAsync(Cancel));
    }

    [Fact]
    public async Task RelationshipApprovalCannotUseAnEmployeeOfTheWrongSide()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker brokerage = await work.AddBrokerAsync();
        Organization insurer = await work.AddOrganizationAsync("InsuranceCompany");
        OrganizationRelationship relationship = NewRelationship(brokerage, insurer);
        work.Org.Add(relationship);
        await work.Org.SaveChangesAsync(Cancel);

        work.Org.Add(NewApproval(relationship, brokerage.MembershipId, "Insurer"));
        await AssertRejectedByAsync(work.Org, "FK_Org_RelationshipApproval_Org_Membership_ApproverOrganizationId_ApproverMembershipId");
    }

    private static OrganizationRelationship NewRelationship(Broker brokerage, Organization insurer) => new()
    {
        OrganizationRelationshipId = Guid.NewGuid(),
        BrokerageOrganizationId = brokerage.OrganizationId,
        InsurerOrganizationId = insurer.OrganizationId,
        ProposalVersionId = Guid.NewGuid(),
        RelationshipState = "Active",
        EffectiveFrom = Now,
    };

    private static async Task<Guid> AddReferralAsync(SyntheticUnitOfWork work, ClmDbContext claims, Broker brokerage,
        Guid insurerId, OrganizationRelationshipEvidence relationship)
    {
        var record = await work.AddDraftCaseAsync(brokerage);
        var (document, evidenceVersion) = await work.AddDocumentAsync(record, brokerage);
        Guid requestId = Guid.NewGuid();
        Guid referralId = Guid.NewGuid();
        claims.AddRange(
            new ClaimRequest
            {
                OwnerTenantId = brokerage.TenantId, CaseId = record.CaseId, RequestId = requestId,
                CreatedAt = Now, UpdatedAt = Now,
            },
            new ClaimVersion
            {
                OwnerTenantId = brokerage.TenantId, CaseId = record.CaseId, RequestId = requestId,
                VersionNumber = 1, InsurerOrganizationId = insurerId,
            },
            new ClaimReferral
            {
                ReferralId = referralId, OwnerTenantId = brokerage.TenantId, CaseId = record.CaseId, RequestId = requestId,
                ClaimVersionNumber = 1, InsurerOrganizationId = insurerId,
                RelationshipId = relationship.RelationshipId, RelationshipProposalVersionId = relationship.ProposalVersionId,
                CoverageEvidenceDocumentId = document.DocumentId, CoverageEvidenceVersionId = evidenceVersion.VersionId,
                SubmittedAt = Now,
            });
        await claims.SaveChangesAsync(Cancel);
        return referralId;
    }

    private static RelationshipApproval NewApproval(OrganizationRelationship relationship, Guid membershipId, string side) => new()
    {
        RelationshipApprovalId = Guid.NewGuid(),
        RelationshipId = relationship.OrganizationRelationshipId,
        ProposalVersionId = relationship.ProposalVersionId,
        BrokerageOrganizationId = relationship.BrokerageOrganizationId,
        InsurerOrganizationId = relationship.InsurerOrganizationId,
        ApprovalSide = side,
        ApproverOrganizationId = side == "Brokerage"
            ? relationship.BrokerageOrganizationId
            : relationship.InsurerOrganizationId,
        ApproverMembershipId = membershipId,
        ApprovalOutcome = "Approved",
        DecidedAt = Now,
    };
}
