using System.Data.SqlTypes;
using System.Net;
using System.Text.Json;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Clm.Api;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Api;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Tenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlOrganizationRelationshipTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PlatformDirectoryPagesStoredRelationshipsAcrossBrokeragesAndAuditsReads()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        await using OrgDbContext org = OrgDbContext.Create(connection);
        Organization insurer = new()
        {
            OrganizationId = Guid.NewGuid(), OrganizationType = "InsuranceCompany", DisplayName = "Synthetic directory insurer",
            AccessState = "Active", StateEffectiveAt = Now,
        };
        Broker firstBrokerage = data.A.Broker;
        Broker secondBrokerage = data.B.Broker;
        OrganizationRelationship[] relationships = Enumerable.Range(0, 51).Select(index =>
        {
            OrganizationRelationship relationship = NewRelationship(index == 0 ? secondBrokerage : firstBrokerage, insurer);
            relationship.RelationshipState = index switch { 0 => "Active", 1 => "Suspended", 2 => "Ended", _ => "Pending" };
            relationship.EffectiveFrom = index < 3 ? Now : null;
            relationship.EffectiveUntil = index == 0 ? Now.AddDays(1) : null;
            return relationship;
        }).ToArray();

        try
        {
            org.Add(insurer);
            org.AddRange(relationships);
            await org.SaveChangesAsync(Cancel);

            const string path = "/api/platform/organization-relationships";
            await data.GrantRoleAsync(firstBrokerage, RoleTypes.BrokerageAdmin, TenantOperations.ReadRelationships);
            using HttpClient admin = await host.SignedInAsync(
                firstBrokerage.AccountId, firstBrokerage.MembershipId, firstBrokerage.OrganizationId);
            using HttpResponseMessage denied = await admin.GetAsync(path, Cancel);
            await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");

            (Guid actor, _, HttpClient browser) = await SqlPlatformOrganizationTests.PlatformSignInAsync(host, connection);
            using var platform = browser;
            int total = await org.OrganizationRelationships.CountAsync(Cancel);
            int pageCount = (total + 49) / 50;
            List<PlatformRelationship> observed = [];
            for (int page = 1; page <= pageCount; page++)
            {
                using HttpResponseMessage response = await platform.GetAsync(page == 1 ? path : path + $"?page={page}", Cancel);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.True(response.Headers.CacheControl?.NoStore);
                JsonElement body = await ReadBodyAsync(response);
                PlatformRelationship[] records = body.GetProperty("items").Deserialize<PlatformRelationship[]>(JsonSerializerOptions.Web)!;
                Assert.Equal(Math.Min(50, total - observed.Count), records.Length);
                JsonElement nextPage = body.GetProperty("nextPage");
                Assert.Equal(page < pageCount ? page + 1 : (int?)null,
                    nextPage.ValueKind == JsonValueKind.Null ? null : nextPage.GetInt32());
                observed.AddRange(records);
            }

            Assert.Equal(total, observed.Select(x => x.RelationshipId).Distinct().Count());
            PlatformRelationship[] seeded = observed.Where(x => x.InsurerOrganizationId == insurer.OrganizationId).ToArray();
            Assert.Equal(relationships.Length, seeded.Length);
            var names = await org.Organizations
                .Where(x => x.OrganizationId == firstBrokerage.OrganizationId || x.OrganizationId == secondBrokerage.OrganizationId)
                .ToDictionaryAsync(x => x.OrganizationId, x => x.DisplayName, Cancel);
            var expected = relationships.ToDictionary(x => x.OrganizationRelationshipId);
            foreach (PlatformRelationship item in seeded)
            {
                OrganizationRelationship relationship = expected[item.RelationshipId];
                Assert.Equal(new PlatformRelationship(relationship.OrganizationRelationshipId,
                    relationship.BrokerageOrganizationId, names[relationship.BrokerageOrganizationId],
                    insurer.OrganizationId, insurer.DisplayName, relationship.ProposalVersionId,
                    relationship.RelationshipState, relationship.EffectiveFrom, relationship.EffectiveUntil), item);
            }
            Guid[] firstBrokerageIds = seeded.Where(x => x.BrokerageOrganizationId == firstBrokerage.OrganizationId)
                .Select(x => x.RelationshipId).ToArray();
            Assert.Equal(firstBrokerageIds.OrderBy(id => new SqlGuid(id)), firstBrokerageIds);

            await using AudDbContext audit = AudDbContext.Create(connection);
            AuditEnvelope[] observations = await audit.AuditEnvelopes.IgnoreQueryFilters().Where(x =>
                x.ActionCode == "PlatformRelationship.List" && (x.ActorAccountId == actor || x.ActorAccountId == firstBrokerage.AccountId))
                .ToArrayAsync(Cancel);
            Assert.Equal(pageCount, observations.Length);
            Assert.Equal(pageCount, observations.Select(x => x.CorrelationId).Distinct().Count());
            Assert.All(observations, x =>
            {
                Assert.Equal(actor, x.ActorAccountId);
                Assert.Equal("B", x.EvidenceClass);
                Assert.Equal("SensitiveAccess", x.AuditKind);
                Assert.Equal("OrganizationRelationshipDirectory", x.ResourceKind);
                Assert.Equal(Guid.Empty, x.ResourceId);
                Assert.Null(x.OwnerTenantId);
                Assert.Null(x.ActingOrganizationId);
                Assert.False(string.IsNullOrWhiteSpace(x.CorrelationId));
            });
        }
        finally
        {
            await org.OrganizationRelationships.Where(x => x.InsurerOrganizationId == insurer.OrganizationId)
                .ExecuteDeleteAsync(CancellationToken.None);
            await org.Organizations.Where(x => x.OrganizationId == insurer.OrganizationId)
                .ExecuteDeleteAsync(CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PlatformHistoryReadsOnlyPersistedDecisionsAndAuditsEachPage(bool sameDecisionTime)
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        await using OrgDbContext org = OrgDbContext.Create(connection);
        Broker brokerage = data.A.Broker;
        Broker otherBrokerage = data.B.Broker;
        Organization insurer = new()
        {
            OrganizationId = Guid.NewGuid(), OrganizationType = "InsuranceCompany", DisplayName = "Synthetic insurer",
            AccessState = "Active", StateEffectiveAt = Now,
        };
        Membership insurerMember = new()
        {
            MembershipId = Guid.NewGuid(), OrganizationId = insurer.OrganizationId, AccountId = otherBrokerage.AccountId,
            MembershipState = "Active", EffectiveFrom = Now,
        };
        OrganizationRelationship relationship = NewRelationship(brokerage, insurer);
        OrganizationRelationship unrelated = NewRelationship(otherBrokerage, insurer);
        unrelated.RelationshipState = "Pending";
        OrganizationRelationship withoutDecisions = NewRelationship(brokerage, insurer);
        withoutDecisions.RelationshipState = "Ended";
        withoutDecisions.EffectiveUntil = withoutDecisions.EffectiveFrom!.Value.AddDays(1);

        RelationshipApproval brokerDecision = NewApproval(relationship, brokerage.MembershipId, "Brokerage");
        RelationshipApproval insurerDecision = NewApproval(relationship, insurerMember.MembershipId, "Insurer");
        Guid[] ids = new[] { new SqlGuid(Guid.NewGuid()), new SqlGuid(Guid.NewGuid()) }.Order().Select(x => x.Value).ToArray();
        insurerDecision.RelationshipApprovalId = ids[0];
        brokerDecision.RelationshipApprovalId = ids[1];
        insurerDecision.DecidedAt = sameDecisionTime ? brokerDecision.DecidedAt : brokerDecision.DecidedAt.AddMinutes(1);
        RelationshipApproval rejection = NewApproval(unrelated, insurerMember.MembershipId, "Insurer");
        rejection.ApprovalOutcome = "Rejected";

        try
        {
            org.AddRange(insurer, insurerMember, relationship, unrelated, withoutDecisions,
                brokerDecision, insurerDecision, rejection);
            await org.SaveChangesAsync(Cancel);

            await data.GrantRoleAsync(brokerage, RoleTypes.BrokerageAdmin, TenantOperations.ReadRelationships);
            using HttpClient admin = await host.SignedInAsync(brokerage.AccountId, brokerage.MembershipId, brokerage.OrganizationId);
            using HttpClient carrier = await host.SignedInAsync(insurerMember.AccountId, insurerMember.MembershipId, insurer.OrganizationId);
            string path = HistoryPath(relationship.OrganizationRelationshipId);
            using HttpResponseMessage brokerageDenied = await admin.GetAsync(path, Cancel);
            await AssertProblemAsync(brokerageDenied, HttpStatusCode.Forbidden, "access_denied");
            using HttpResponseMessage insurerDenied = await carrier.GetAsync(path, Cancel);
            await AssertProblemAsync(insurerDenied, HttpStatusCode.Forbidden, "access_denied");

            (Guid actor, _, HttpClient browser) = await SqlPlatformOrganizationTests.PlatformSignInAsync(host, connection);
            using var platform = browser;
            DateTimeOffset beforeReads = host.Clock.GetUtcNow();
            using HttpResponseMessage first = await platform.GetAsync(path + "?pageSize=1", Cancel);
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            Assert.True(first.Headers.CacheControl?.NoStore);
            JsonElement firstPage = await ReadBodyAsync(first);
            Assert.Equal(relationship.OrganizationRelationshipId, firstPage.GetProperty("relationshipId").GetGuid());
            Assert.Equal(2, firstPage.GetProperty("nextPage").GetInt32());
            AssertDecision(sameDecisionTime ? brokerDecision : insurerDecision, firstPage);

            using HttpResponseMessage second = await platform.GetAsync(path + "?pageSize=1&page=2", Cancel);
            Assert.Equal(HttpStatusCode.OK, second.StatusCode);
            JsonElement secondPage = await ReadBodyAsync(second);
            Assert.Equal(JsonValueKind.Null, secondPage.GetProperty("nextPage").ValueKind);
            AssertDecision(sameDecisionTime ? insurerDecision : brokerDecision, secondPage);

            using HttpResponseMessage other = await platform.GetAsync(HistoryPath(unrelated.OrganizationRelationshipId), Cancel);
            Assert.Equal(HttpStatusCode.OK, other.StatusCode);
            AssertDecision(rejection, await ReadBodyAsync(other));

            using HttpResponseMessage empty = await platform.GetAsync(HistoryPath(withoutDecisions.OrganizationRelationshipId), Cancel);
            Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
            JsonElement emptyPage = await ReadBodyAsync(empty);
            Assert.Empty(emptyPage.GetProperty("items").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, emptyPage.GetProperty("nextPage").ValueKind);

            using HttpResponseMessage missing = await platform.GetAsync(HistoryPath(Guid.NewGuid()), Cancel);
            await AssertProblemAsync(missing, HttpStatusCode.NotFound, "resource_unavailable");
            byte[] storedVersion = await org.OrganizationRelationships.Where(x => x.OrganizationRelationshipId == relationship.OrganizationRelationshipId)
                .Select(x => x.RowVersion).SingleAsync(Cancel);
            Assert.Equal(relationship.RowVersion, storedVersion);

            await using AudDbContext audit = AudDbContext.Create(connection);
            AuditEnvelope[] observations = await audit.AuditEnvelopes.IgnoreQueryFilters()
                .Where(x => x.ActionCode == "PlatformRelationship.ReadHistory"
                    && (x.ActorAccountId == actor || x.ResourceId == relationship.OrganizationRelationshipId))
                .ToArrayAsync(Cancel);
            Assert.Equal(4, observations.Length);
            Assert.Equal(4, observations.Select(x => x.CorrelationId).Distinct().Count());
            Assert.Equal(2, observations.Count(x => x.ResourceId == relationship.OrganizationRelationshipId));
            Assert.Single(observations, x => x.ResourceId == unrelated.OrganizationRelationshipId);
            Assert.Single(observations, x => x.ResourceId == withoutDecisions.OrganizationRelationshipId);
            DateTimeOffset afterReads = host.Clock.GetUtcNow();
            Assert.All(observations, x =>
            {
                Assert.Equal(actor, x.ActorAccountId);
                Assert.Equal(x.ResourceId == unrelated.OrganizationRelationshipId ? otherBrokerage.TenantId : brokerage.TenantId, x.OwnerTenantId);
                Assert.Equal("OrganizationRelationship", x.ResourceKind);
                Assert.Equal("B", x.EvidenceClass);
                Assert.Equal("SensitiveAccess", x.AuditKind);
                Assert.Equal("Succeeded", x.OutcomeCode);
                Assert.False(string.IsNullOrWhiteSpace(x.CorrelationId));
                Assert.InRange(x.OccurredAt, beforeReads, afterReads);
                Assert.Equal(TimeSpan.Zero, x.OccurredAt.Offset);
            });
        }
        finally
        {
            await org.RelationshipApprovals.Where(x => x.InsurerOrganizationId == insurer.OrganizationId)
                .ExecuteDeleteAsync(CancellationToken.None);
            await org.OrganizationRelationships.Where(x => x.InsurerOrganizationId == insurer.OrganizationId)
                .ExecuteDeleteAsync(CancellationToken.None);
            await org.Memberships.Where(x => x.MembershipId == insurerMember.MembershipId)
                .ExecuteDeleteAsync(CancellationToken.None);
            await org.Organizations.Where(x => x.OrganizationId == insurer.OrganizationId)
                .ExecuteDeleteAsync(CancellationToken.None);
        }
    }

    private static string HistoryPath(Guid id) => $"/api/platform/organization-relationships/{id}/history";

    private static void AssertDecision(RelationshipApproval expected, JsonElement page)
    {
        JsonElement decision = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(7, decision.EnumerateObject().Count());
        Assert.Equal(expected.RelationshipApprovalId, decision.GetProperty("relationshipApprovalId").GetGuid());
        Assert.Equal(expected.ProposalVersionId, decision.GetProperty("proposalVersionId").GetGuid());
        Assert.Equal(expected.ApprovalSide, decision.GetProperty("approvalSide").GetString());
        Assert.Equal(expected.ApprovalOutcome, decision.GetProperty("approvalOutcome").GetString());
        Assert.Equal(expected.ApproverOrganizationId, decision.GetProperty("approverOrganizationId").GetGuid());
        Assert.Equal(expected.ApproverMembershipId, decision.GetProperty("approverMembershipId").GetGuid());
        Assert.Equal(expected.DecidedAt, decision.GetProperty("decidedAt").GetDateTimeOffset());
        Assert.Equal(TimeSpan.Zero, decision.GetProperty("decidedAt").GetDateTimeOffset().Offset);
    }

    [Fact]
    public async Task RelationshipAuthorityRequiresBothApprovalsAndBothOrganizationsActive()
    {
        await using SyntheticUnitOfWork work = await BeginAsync(schema);
        Broker brokerage = await work.AddBrokerAsync();
        Broker anotherBrokerage = await work.AddBrokerAsync();
        Organization insurer = await work.AddOrganizationAsync("InsuranceCompany");
        var office = await work.Org.Organizations.SingleAsync(x => x.OrganizationId == brokerage.OrganizationId, Cancel);
        // Distinct names catch a projection from the wrong side of the relationship.
        office.DisplayName = "Synthetic receiving brokerage";
        insurer.DisplayName = "Synthetic sending insurer";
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
        OrganizationRelationshipEvidence expected = new(relationship.OrganizationRelationshipId, relationship.ProposalVersionId)
        {
            InsurerName = insurer.DisplayName,
        };
        Assert.Equal(expected, await authority.LockActiveAsync(
            brokerage.TenantId, insurer.OrganizationId, work.Transaction, Cancel));
        Assert.Equal(new RelatedInsurer(insurer.OrganizationId, insurer.DisplayName),
            Assert.Single(await authority.ListActiveInsurersAsync(brokerage.TenantId, Cancel)));
        Assert.Equal(new InsurerRelationshipAccess(brokerage.TenantId, expected.RelationshipId, expected.ProposalVersionId)
            { BrokerageName = office.DisplayName },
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

        insurer.AccessState = "Active";
        insurer.SuspensionKind = null;
        office.AccessState = "Suspended";
        office.SuspensionKind = "Commercial";
        await work.Org.SaveChangesAsync(Cancel);
        Assert.Null(await authority.LockActiveAsync(brokerage.TenantId, insurer.OrganizationId, work.Transaction, Cancel));
        Assert.Empty(await authority.ListActiveInsurersAsync(brokerage.TenantId, Cancel));
        Assert.Empty(await authority.ListActiveRelationshipsForInsurerAsync(insurer.OrganizationId, Cancel));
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
