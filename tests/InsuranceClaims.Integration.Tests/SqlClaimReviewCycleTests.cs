using System.Net;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlClaimReviewCycleTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ResponseObjectionAndRevisionStayBoundToTheOriginalInsurerAndVersion()
    {
        string connectionString = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connectionString);
        Guid insurerId = Guid.NewGuid();
        Guid membershipId = Guid.NewGuid();
        try
        {
            Guid requestId = Guid.NewGuid();
            Guid referralId = await SeedReferralAsync(connectionString, data, insurerId, membershipId, requestId);
            await data.GrantRoleAsync(new Broker(data.B.Broker.AccountId, insurerId, Guid.Empty, membershipId),
                RoleTypes.InsuranceClaimsOperator, TenantOperations.ReadInsurerClaimReferrals,
                TenantOperations.StartInsurerClaimReviews, TenantOperations.RespondToInsurerClaimReferrals);
            await data.GrantRoleAsync(data.A.Broker, RoleTypes.Broker, TenantOperations.ReadClaimDrafts,
                TenantOperations.ReviseClaimRequests, TenantOperations.RegisterClaimObjections, TenantOperations.ReadClaimFinancials);

            await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString));
            using HttpClient carrier = await host.SignedInAsync(data.B.Broker.AccountId, membershipId, insurerId);
            var owner = data.A.Broker;
            using HttpClient broker = await host.SignedInAsync(owner.AccountId, owner.MembershipId, owner.OrganizationId);
            string path = $"/api/insurer/claim-referrals/{referralId}";
            using HttpResponseMessage initial = await carrier.GetAsync(path, Cancel);
            Assert.Equal(HttpStatusCode.OK, initial.StatusCode);
            using HttpResponseMessage review = await carrier.PostWithHeaderIfMatchAsync(path + "/review",
                new { claimVersionNumber = 1 }, initial.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, review.StatusCode);
            using HttpResponseMessage stale = await carrier.PostWithHeaderIfMatchAsync(path + "/response",
                new { claimVersionNumber = 1, outcome = "RequiresCorrection", reason = "Synthetic correction" },
                initial.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
            using HttpResponseMessage response = await carrier.PostWithHeaderIfMatchAsync(path + "/response",
                new { claimVersionNumber = 1, outcome = "RequiresCorrection", reason = "Synthetic correction" },
                review.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            string claim = $"/api/cases/{data.A.CaseId}/claims/{requestId}";
            using HttpResponseMessage objection = await broker.PostWithHeaderIfMatchAsync(claim + "/responses/1/objections",
                new { reason = "Synthetic internal objection" }, response.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.Created, objection.StatusCode);
            using HttpResponseMessage readiness = await broker.GetAsync($"/api/cases/{data.A.CaseId}/closure-readiness", Cancel);
            Assert.Contains("claim_objection_pending", (await ReadBodyAsync(readiness))
                .GetProperty("blockers").EnumerateArray().Select(x => x.GetString()));
            using HttpResponseMessage revised = await broker.PostWithHeaderIfMatchAsync(claim + "/revise",
                new { reason = "Synthetic revision" }, objection.Headers.ETag!.Tag);
            Assert.Equal(HttpStatusCode.OK, revised.StatusCode);
            var body = await ReadBodyAsync(revised);
            Assert.Equal(2, body.GetProperty("versionNumber").GetInt32());
            Assert.Equal(insurerId, body.GetProperty("insurerOrganizationId").GetGuid());
            using HttpResponseMessage preserved = await broker.GetAsync(claim + "/responses/1", Cancel);
            Assert.Equal("Synthetic correction", (await ReadBodyAsync(preserved)).GetProperty("reason").GetString());
            using HttpResponseMessage old = await carrier.GetAsync(path, Cancel);
            Assert.Equal("RequiresCorrection", (await ReadBodyAsync(old)).GetProperty("state").GetString());
        }
        finally
        {
            await using var connection = new Microsoft.Data.SqlClient.SqlConnection(connectionString);
            await connection.OpenAsync(CancellationToken.None);
            await using var command = connection.CreateCommand();
            command.CommandText = """
                DELETE o FROM dbo.Clm_ClaimObjection o JOIN dbo.Clm_ClaimReferral r ON r.ReferralId = o.ReferralId WHERE r.InsurerOrganizationId = @insurer;
                DELETE e FROM dbo.Clm_ClaimReviewEvent e JOIN dbo.Clm_ClaimReferral r ON r.ReferralId = e.ReferralId WHERE r.InsurerOrganizationId = @insurer;
                DELETE dbo.Clm_ClaimReferral WHERE InsurerOrganizationId = @insurer;
                UPDATE dbo.Clm_ClaimVersion SET InsurerOrganizationId = NULL WHERE InsurerOrganizationId = @insurer;
                DELETE dbo.Iam_ReferenceSession WHERE ActingOrganizationId = @insurer;
                DELETE dbo.Org_RelationshipApproval WHERE InsurerOrganizationId = @insurer;
                DELETE dbo.Org_OrganizationRelationship WHERE InsurerOrganizationId = @insurer;
                DELETE dbo.Org_MembershipRoleGrant WHERE OrganizationId = @insurer;
                DELETE dbo.Org_RolePermission WHERE OrganizationId = @insurer;
                DELETE dbo.Org_OrganizationRole WHERE OrganizationId = @insurer;
                DELETE dbo.Org_Permission WHERE OrganizationId = @insurer;
                DELETE dbo.Org_Membership WHERE OrganizationId = @insurer;
                DELETE dbo.Org_Organization WHERE OrganizationId = @insurer;
                """;
            command.Parameters.AddWithValue("@insurer", insurerId);
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static async Task<Guid> SeedReferralAsync(string connectionString, TwoTenants data, Guid insurerId,
        Guid membershipId, Guid requestId)
    {
        var owner = data.A.Broker;
        var relation = new OrganizationRelationship
        {
            OrganizationRelationshipId = Guid.NewGuid(), BrokerageOrganizationId = owner.OrganizationId,
            InsurerOrganizationId = insurerId, ProposalVersionId = Guid.NewGuid(), RelationshipState = "Active", EffectiveFrom = Now,
        };
        RelationshipApproval Approval(string side, Guid organization, Guid membership) => new()
        {
            RelationshipApprovalId = Guid.NewGuid(), RelationshipId = relation.OrganizationRelationshipId,
            BrokerageOrganizationId = owner.OrganizationId, InsurerOrganizationId = insurerId,
            ProposalVersionId = relation.ProposalVersionId, ApprovalSide = side, ApproverOrganizationId = organization,
            ApproverMembershipId = membership, ApprovalOutcome = "Approved", DecidedAt = Now,
        };
        await using (OrgDbContext org = OrgDbContext.Create(connectionString))
        {
            org.AddRange(new Organization
            {
                OrganizationId = insurerId, OrganizationType = "InsuranceCompany", DisplayName = "Synthetic insurer",
                AccessState = "Active", StateEffectiveAt = Now,
            }, new Membership
            {
                MembershipId = membershipId, OrganizationId = insurerId, AccountId = data.B.Broker.AccountId,
                MembershipState = "Active", EffectiveFrom = Now,
            }, relation, Approval("Brokerage", owner.OrganizationId, owner.MembershipId), Approval("Insurer", insurerId, membershipId));
            await org.SaveChangesAsync(Cancel);
        }

        Guid caseId = data.A.CaseId;
        await data.ExecuteAsync("UPDATE dbo.Case_CaseRecord SET State = 'Open' WHERE CaseId = @id", caseId);
        TestTenant tenant = TestTenant.For(owner.TenantId);
        await using DocDbContext doc = DocDbContext.Create(connectionString, tenant);
        Guid docVersion = await doc.DocumentVersions.Where(x => x.DocumentId == data.A.DocumentId)
            .Select(x => x.VersionId).SingleAsync(Cancel);
        await using ClmDbContext clm = ClmDbContext.Create(connectionString, tenant);
        Guid referralId = Guid.NewGuid();
        clm.AddRange(new ClaimRequest
        {
            OwnerTenantId = owner.TenantId, CaseId = caseId, RequestId = requestId,
            State = "Submitted", CreatedAt = Now, UpdatedAt = Now,
        }, new ClaimVersion
        {
            OwnerTenantId = owner.TenantId, CaseId = caseId, RequestId = requestId, VersionNumber = 1,
            ClaimKind = "Financial", InsurerOrganizationId = insurerId,
        }, new ClaimReferral
        {
            OwnerTenantId = owner.TenantId, CaseId = caseId, RequestId = requestId, ReferralId = referralId,
            ClaimVersionNumber = 1, InsurerOrganizationId = insurerId, RelationshipId = relation.OrganizationRelationshipId,
            RelationshipProposalVersionId = relation.ProposalVersionId, CoverageEvidenceDocumentId = data.A.DocumentId,
            CoverageEvidenceVersionId = docVersion, SubmittedAt = Now,
        });
        await clm.SaveChangesAsync(Cancel);
        return referralId;
    }
}
