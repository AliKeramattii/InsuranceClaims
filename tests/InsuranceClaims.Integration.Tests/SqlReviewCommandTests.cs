using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Review confirmation, duplicate decisions and document requests on the real database.</summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlReviewCommandTests(SqlSchemaFixture schema)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnOperatorConfirms_Once_AndAnOpenDocumentRequestDoesNotPreventIt()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid caseId = await s.AddOpenCaseAsync(s.Data.A);
        using HttpResponseMessage asked = await client.PostWithKeyAsync(Requests(caseId), Ask(), NewKey());
        Assert.Equal(HttpStatusCode.Created, asked.StatusCode);
        string before = await s.CaseETagAsync(client, caseId);

        using HttpResponseMessage confirmed = await client.PostWithHeaderIfMatchAsync(
            Confirm(caseId), new { note = "Synthetic note" }, before);

        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.NotEqual(before, confirmed.Headers.ETag!.Tag);
        Assert.Equal("Ready", (await ReadBodyAsync(confirmed)).GetProperty("reviewReadiness").GetString());
        JsonElement stored = await s.CaseAsync(client, caseId);
        Assert.Equal("Open", stored.GetProperty("state").GetString());
        Assert.Equal("Ready", stored.GetProperty("reviewReadiness").GetString());
        AuditEnvelope audit = Assert.Single(
            await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Case.ConfirmReview");
        Assert.Equal(caseId, audit.ResourceId);

        using HttpResponseMessage again = await client.PostWithHeaderIfMatchAsync(
            Confirm(caseId), new { }, confirmed.Headers.ETag.Tag);
        await AssertProblemAsync(again, HttpStatusCode.Conflict, "review_already_confirmed");
    }

    [Fact]
    public async Task Confirm_NeedsAnOpenCase_AndTheCurrentETag()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid open = await s.AddOpenCaseAsync(s.Data.A);

        using HttpResponseMessage draft = await client.PostWithHeaderIfMatchAsync(
            Confirm(s.Data.A.CaseId), new { }, await s.Data.ETagAsync(s.Data.A));
        using HttpResponseMessage stale =
            await client.PostWithHeaderIfMatchAsync(Confirm(open), new { }, "\"c3RhbGU\"");
        using HttpResponseMessage missing = await client.PostWithHeaderIfMatchAsync(Confirm(open), new { });

        await AssertProblemAsync(draft, HttpStatusCode.Conflict, "case_not_open");
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");
        await AssertProblemAsync(missing, HttpStatusCode.PreconditionRequired, "precondition_required");
        Assert.DoesNotContain(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Case.ConfirmReview");
    }

    [Fact]
    public async Task ABrokerMarksADuplicate_AndBothCasesAreKept()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid original = await s.AddOpenCaseAsync(s.Data.A);
        Guid copy = await s.AddOpenCaseAsync(s.Data.A);
        string version = await s.CaseETagAsync(client, copy);

        using HttpResponseMessage marked = await client.PostWithHeaderIfMatchAsync(
            Duplicate(copy), Of(original), version);

        Assert.Equal(HttpStatusCode.OK, marked.StatusCode);
        JsonElement body = await ReadBodyAsync(marked);
        Assert.Equal("Duplicate", body.GetProperty("state").GetString());
        Assert.Equal(original, body.GetProperty("duplicateOfCaseId").GetGuid());
        Assert.Equal("Open", (await s.CaseAsync(client, original)).GetProperty("state").GetString());
        Assert.Single(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Case.MarkDuplicate");

        using HttpResponseMessage stale = await client.PostWithHeaderIfMatchAsync(
            Duplicate(copy), Of(original), version);
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");

        Guid third = await s.AddOpenCaseAsync(s.Data.A);
        using HttpResponseMessage chain = await client.PostWithHeaderIfMatchAsync(
            Duplicate(original), Of(third), await s.CaseETagAsync(client, original));
        await AssertProblemAsync(chain, HttpStatusCode.Conflict, "duplicate_history_requires_review");
        Assert.Equal("Open", (await s.CaseAsync(client, original)).GetProperty("state").GetString());

        // The duplicate cannot be the original of another case.
        using HttpResponseMessage reverse = await client.PostWithHeaderIfMatchAsync(
            Duplicate(original), Of(copy), await s.CaseETagAsync(client, original));
        await AssertProblemAsync(reverse, HttpStatusCode.Conflict, "duplicate_target_unavailable");
    }

    [Theory]
    [InlineData("assessment")]
    [InlineData("claim")]
    public async Task ADuplicateWithPriorWorkStaysOpenWithoutRecordingADecision(string history)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid original = await s.AddOpenCaseAsync(s.Data.A);
        Guid copy = await s.AddOpenCaseAsync(s.Data.A);
        Broker owner = s.Data.A.Broker;
        if (history == "assessment")
        {
            await using AsmDbContext assessments = AsmDbContext.Create(schema.RequireConnectionString(), TestTenant.For(owner.TenantId));
            assessments.Offers.Add(new AssessmentOffer
            {
                OwnerTenantId = owner.TenantId, CaseId = copy, OfferId = Guid.NewGuid(), State = "Expired",
                CreatedAt = Now.AddDays(-2), ExpiresAt = Now.AddDays(-1), CreatedByAccountId = owner.AccountId,
            });
            await assessments.SaveChangesAsync(Cancel);
        }
        else
        {
            await using ClmDbContext claims = ClmDbContext.Create(schema.RequireConnectionString(), TestTenant.For(owner.TenantId));
            claims.Requests.Add(new ClaimRequest
            {
                OwnerTenantId = owner.TenantId, CaseId = copy, RequestId = Guid.NewGuid(), State = "Cancelled",
                CreatedAt = Now.AddDays(-1), UpdatedAt = Now, CancellationReason = "Synthetic cancellation",
            });
            await claims.SaveChangesAsync(Cancel);
        }

        string version = await s.CaseETagAsync(client, copy);
        using HttpResponseMessage refused = await client.PostWithHeaderIfMatchAsync(Duplicate(copy), Of(original), version);
        await AssertProblemAsync(refused, HttpStatusCode.Conflict, "duplicate_history_requires_review");

        Assert.Equal(version, await s.CaseETagAsync(client, copy));
        Assert.Equal("Open", (await s.CaseAsync(client, copy)).GetProperty("state").GetString());
        Assert.DoesNotContain(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Case.MarkDuplicate");
        Assert.DoesNotContain(await s.Data.OutboxAsync(s.Data.A), x => x.EventType == "Case.MarkedDuplicate");

        // Linking to this case as the original does not retire it or disturb its histories.
        using HttpResponseMessage marked = await client.PostWithHeaderIfMatchAsync(
            Duplicate(original), Of(copy), await s.CaseETagAsync(client, original));
        Assert.Equal(HttpStatusCode.OK, marked.StatusCode);
        Assert.Equal("Open", (await s.CaseAsync(client, copy)).GetProperty("state").GetString());
    }

    [Fact]
    public async Task MarkingADuplicateAndCreatingItsClaimDraftCannotBothCommit()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.Broker, TenantOperations.ManageClaimDrafts);
        using HttpClient broker = await s.SignedInAsync(s.Data.A);
        using HttpClient claimBroker = await s.SignedInAsync(s.Data.A);
        Guid original = await s.AddOpenCaseAsync(s.Data.A);
        Guid copy = await s.AddOpenCaseAsync(s.Data.A);
        string version = await s.CaseETagAsync(broker, copy);

        Task<HttpResponseMessage> mark = broker.PostWithHeaderIfMatchAsync(Duplicate(copy), Of(original), version);
        Task<HttpResponseMessage> create = claimBroker.PostWithKeyAsync($"/api/cases/{copy}/claims", new { }, NewKey());
        await Task.WhenAll(mark, create);
        using HttpResponseMessage duplicate = await mark;
        using HttpResponseMessage claim = await create;

        if (claim.StatusCode == HttpStatusCode.Created)
        {
            await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, "duplicate_history_requires_review");
            Assert.Equal("Open", (await s.CaseAsync(broker, copy)).GetProperty("state").GetString());
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
            await AssertProblemAsync(claim, HttpStatusCode.Conflict, "case_not_open");
            Assert.Equal("Duplicate", (await s.CaseAsync(broker, copy)).GetProperty("state").GetString());
        }
    }

    [Fact]
    public async Task TheOriginal_MustBeAnotherOpenCaseOfTheSameBrokerage()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid open = await s.AddOpenCaseAsync(s.Data.A);
        Guid foreign = await s.AddOpenCaseAsync(s.Data.B);
        string version = await s.CaseETagAsync(client, open);

        foreach (Guid target in new[] { open, foreign, s.Data.A.CaseId, Guid.NewGuid() })
        {
            using HttpResponseMessage refused = await client.PostWithHeaderIfMatchAsync(
                Duplicate(open), Of(target), version);
            await AssertProblemAsync(refused, HttpStatusCode.Conflict, "duplicate_target_unavailable");
        }

        Assert.Equal(version, await s.CaseETagAsync(client, open));
    }

    [Fact]
    public async Task ADocumentRequest_IsCreatedOnce_Listed_Read_AndAudited()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string path = Requests(s.Data.A.CaseId);
        string key = NewKey();

        using HttpResponseMessage first = await client.PostWithKeyAsync(path, Ask(), key);
        using HttpResponseMessage replay = await client.PostWithKeyAsync(path, Ask(), key);
        using HttpResponseMessage other = await client.PostWithKeyAsync(path, Ask("Synthetic other"), key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(first.Headers.ETag, replay.Headers.ETag);
        Assert.Equal(first.Headers.Location, replay.Headers.Location);
        Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
        await AssertProblemAsync(other, HttpStatusCode.Conflict, "idempotency_conflict");
        using HttpResponseMessage list = await client.GetAsync(path, Cancel);
        Assert.Equal(1, (await ReadBodyAsync(list)).GetProperty("items").GetArrayLength());
        using HttpResponseMessage read = await client.GetAsync(first.Headers.Location, Cancel);
        Assert.Equal(first.Headers.ETag, read.Headers.ETag);
        Assert.Single(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "DocumentRequest.Create");

        using HttpResponseMessage stranger = await client.PostWithKeyAsync(
            path, new { items = new[] { new { description = "Synthetic", recipientPartyId = Guid.NewGuid() } } },
            NewKey());
        await AssertProblemAsync(stranger, HttpStatusCode.BadRequest, "invalid_request");
    }

    [Fact]
    public async Task DocumentRequests_PageByCase_AndDetailUsesTheFullRequestKey()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        Guid caseId = await s.AddOpenCaseAsync(s.Data.A);
        Guid otherCaseId = await s.AddOpenCaseAsync(s.Data.A);
        Guid older = Guid.NewGuid();
        Guid newer = Guid.NewGuid();
        await s.AddDocumentRequestAsync(caseId, older, "Synthetic older", Now.AddMinutes(-1));
        await s.AddDocumentRequestAsync(caseId, newer, "Synthetic newer", Now);
        await s.AddDocumentRequestAsync(otherCaseId, newer, "Synthetic different case", Now.AddMinutes(1));
        string path = Requests(caseId);

        using HttpResponseMessage first = await client.GetAsync($"{path}?limit=1", Cancel);
        Assert.True(first.Headers.CacheControl?.NoStore == true);
        JsonElement firstPage = await ReadBodyAsync(first);
        Assert.Equal(newer, Assert.Single(firstPage.GetProperty("items").EnumerateArray()).GetProperty("requestId").GetGuid());
        int nextOffset = firstPage.GetProperty("nextOffset").GetInt32();
        using HttpResponseMessage second = await client.GetAsync($"{path}?limit=1&offset={nextOffset}", Cancel);
        JsonElement secondPage = await ReadBodyAsync(second);
        Assert.Equal(older, Assert.Single(secondPage.GetProperty("items").EnumerateArray()).GetProperty("requestId").GetGuid());
        Assert.False(secondPage.TryGetProperty("nextOffset", out _));

        using HttpResponseMessage detail = await client.GetAsync($"{path}/{newer}", Cancel);
        Assert.True(detail.Headers.CacheControl?.NoStore == true);
        JsonElement item = Assert.Single((await ReadBodyAsync(detail)).GetProperty("items").EnumerateArray());
        Assert.Equal("Synthetic newer", item.GetProperty("description").GetString());
    }

    /// <summary>Q-023: cancelling keeps the request and its reason.</summary>
    [Fact]
    public async Task Cancel_KeepsTheRequest_NeedsItsETag_AndWorksOnce()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage created =
            await client.PostWithKeyAsync(Requests(s.Data.A.CaseId),
                new { items = new[] { new { description = "Synthetic optional item", isRequired = false } } }, NewKey());
        string cancel = created.Headers.Location + "/cancel";
        string version = created.Headers.ETag!.Tag;
        var reason = new { reason = "Synthetic: asked by mistake" };

        using HttpResponseMessage missing = await client.PostWithHeaderIfMatchAsync(cancel, reason);
        using HttpResponseMessage caseTag = await client.PostWithHeaderIfMatchAsync(
            cancel, reason, await s.Data.ETagAsync(s.Data.A));
        using HttpResponseMessage cancelled = await client.PostWithHeaderIfMatchAsync(cancel, reason, version);
        using HttpResponseMessage stale = await client.PostWithHeaderIfMatchAsync(cancel, reason, version);
        using HttpResponseMessage again = await client.PostWithHeaderIfMatchAsync(
            cancel, reason, cancelled.Headers.ETag!.Tag);

        await AssertProblemAsync(missing, HttpStatusCode.PreconditionRequired, "precondition_required");
        await AssertProblemAsync(caseTag, HttpStatusCode.PreconditionFailed, "stale_version");
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        JsonElement body = await ReadBodyAsync(cancelled);
        Assert.Equal("Cancelled", body.GetProperty("state").GetString());
        Assert.Equal(reason.reason, body.GetProperty("cancellationReason").GetString());
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");
        await AssertProblemAsync(again, HttpStatusCode.Conflict, "document_request_not_open");
        using HttpResponseMessage list = await client.GetAsync(Requests(s.Data.A.CaseId), Cancel);
        Assert.Equal(1, (await ReadBodyAsync(list)).GetProperty("items").GetArrayLength());
        Assert.Single(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "DocumentRequest.Cancel");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public async Task Cancel_DoesNotRemoveAnUndisposedRequiredOrUnclassifiedItem(bool? isRequired)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        using HttpResponseMessage created = await client.PostWithKeyAsync(Requests(s.Data.A.CaseId),
            new { items = new[] { new { description = "Synthetic protected item", isRequired } } }, NewKey());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using HttpResponseMessage refused = await client.PostWithHeaderIfMatchAsync(
            created.Headers.Location + "/cancel", new { reason = "Synthetic cancellation" }, created.Headers.ETag!.Tag);
        await AssertProblemAsync(refused, HttpStatusCode.Conflict, "required_document_disposition_required");

        using HttpResponseMessage unchanged = await client.GetAsync(created.Headers.Location, Cancel);
        Assert.Equal(created.Headers.ETag, unchanged.Headers.ETag);
        Assert.Equal("Open", (await ReadBodyAsync(unchanged)).GetProperty("state").GetString());
    }

    [Fact]
    public async Task AnotherBrokerage_CanNeitherSeeNorChange()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient own = await s.SignedInAsync(s.Data.A);
        using HttpClient other = await s.SignedInAsync(s.Data.B);
        Guid caseId = await s.AddOpenCaseAsync(s.Data.A);
        using HttpResponseMessage created = await own.PostWithKeyAsync(Requests(caseId), Ask(), NewKey());
        string version = await s.CaseETagAsync(own, caseId);

        HttpResponseMessage[] refused =
        [
            await other.GetAsync(Requests(caseId), Cancel),
            await other.PostWithKeyAsync(Requests(caseId), Ask(), NewKey()),
            await other.GetAsync(created.Headers.Location, Cancel),
            await other.PostWithHeaderIfMatchAsync(
                created.Headers.Location + "/cancel", new { reason = "Synthetic" }, created.Headers.ETag!.Tag),
            await other.PostWithHeaderIfMatchAsync(Confirm(caseId), new { }, version),
            await other.PostWithHeaderIfMatchAsync(Duplicate(caseId), Of(s.Data.B.CaseId), version),
        ];

        foreach (HttpResponseMessage response in refused)
        {
            await AssertProblemAsync(response, HttpStatusCode.NotFound, "resource_unavailable");
            response.Dispose();
        }

        Assert.Equal(version, await s.CaseETagAsync(own, caseId));
    }

    [Theory]
    [InlineData(RoleTypes.Broker)]
    [InlineData(RoleTypes.Operator)]
    public async Task ReviewBelongsToTheOperator_AndDuplicatesToTheBroker(string role)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        Guid original = await s.AddOpenCaseAsync(s.Data.A);
        Guid caseId = await s.AddOpenCaseAsync(s.Data.A);
        // Only this role, holding everything it could be given.
        await s.Data.RevokeRolesAsync(s.Data.A.Broker);
        await s.Data.GrantRoleAsync(
            s.Data.A.Broker, role, TenantOperations.ReadCase, TenantOperations.ConfirmCaseReview,
            TenantOperations.ResolveDuplicateCase);
        using HttpClient client = await s.SignedInAsync(s.Data.A);
        string version = await s.CaseETagAsync(client, caseId);
        bool isOperator = role == RoleTypes.Operator;

        using HttpResponseMessage denied = isOperator
            ? await client.PostWithHeaderIfMatchAsync(Duplicate(caseId), Of(original), version)
            : await client.PostWithHeaderIfMatchAsync(Confirm(caseId), new { }, version);
        using HttpResponseMessage allowed = isOperator
            ? await client.PostWithHeaderIfMatchAsync(Confirm(caseId), new { }, version)
            : await client.PostWithHeaderIfMatchAsync(Duplicate(caseId), Of(original), version);
        using HttpResponseMessage noRequests = await client.GetAsync(Requests(caseId), Cancel);

        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "permission_denied");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await AssertProblemAsync(noRequests, HttpStatusCode.Forbidden, "permission_denied");
    }

    /// <summary>The data step for roles made before these operations existed.</summary>
    [Fact]
    public async Task TheGrantStep_GivesEachRoleTypeOnlyItsOwnOperations()
    {
        // Without the scenario, which already grants some of these operations.
        await using TwoTenants data = await TwoTenants.SeedAsync(schema.RequireConnectionString());
        Broker a = data.A.Broker;
        Broker b = data.B.Broker;
        await data.GrantRoleAsync(b, RoleTypes.Operator, TenantOperations.UpdateDraftCase);

        await using OrgDbContext org = OrgDbContext.Create(schema.RequireConnectionString());
        await org.Database.ExecuteSqlRawAsync(GrantCaseReviewPermissions.GrantSql, Cancel);
        await org.Database.ExecuteSqlRawAsync(GrantCaseReviewPermissions.GrantSql, Cancel);

        async Task<string[]> HeldAsync(Guid organizationId, string roleType) =>
            [.. (await (
                from role in org.OrganizationRoles
                join link in org.RolePermissions on role.RoleId equals link.RoleId
                join permission in org.Permissions on link.PermissionId equals permission.PermissionId
                where role.OrganizationId == organizationId && role.RoleTypeCode == roleType
                select permission.OperationCode).ToListAsync(Cancel))
                .Where(x => x is "Case.ConfirmReview" or "Case.ResolveDuplicate"
                    || x.StartsWith("DocumentRequest.", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)];

        Assert.Equal(
            ["Case.ResolveDuplicate", "DocumentRequest.Manage", "DocumentRequest.Read"],
            await HeldAsync(a.OrganizationId, RoleTypes.Broker));
        Assert.Equal(
            ["Case.ConfirmReview", "DocumentRequest.Manage", "DocumentRequest.Read"],
            await HeldAsync(b.OrganizationId, RoleTypes.Operator));
    }

    private static string Confirm(Guid caseId) => $"/api/cases/{caseId}/review/confirm";

    private static string Duplicate(Guid caseId) => $"/api/cases/{caseId}/duplicate";

    private static string Requests(Guid caseId) => $"/api/cases/{caseId}/document-requests";

    private static object Of(Guid original) => new { originalCaseId = original, reason = "Synthetic: same accident" };

    private static object Ask(string description = "Synthetic photo") =>
        new { items = new[] { new { description, category = "VehiclePhoto" } } };

    private static string NewKey() => Guid.NewGuid().ToString("N");

    private sealed class Scenario(TwoTenants data, ApiTestHost host, string connectionString) : IAsyncDisposable
    {
        internal TwoTenants Data => data;

        internal static async Task<Scenario> StartAsync(SqlSchemaFixture schema)
        {
            string connectionString = schema.RequireConnectionString();
            TwoTenants data = await TwoTenants.SeedAsync(connectionString);
            // The seeded member is a broker; give it the operator role and the broker's new rights too.
            foreach (SeededTenant tenant in new[] { data.A, data.B })
            {
                await data.GrantRoleAsync(
                    tenant.Broker, RoleTypes.Broker, TenantOperations.ResolveDuplicateCase,
                    TenantOperations.ReadDocumentRequests, TenantOperations.ManageDocumentRequests);
                await data.GrantRoleAsync(tenant.Broker, RoleTypes.Operator, TenantOperations.ConfirmCaseReview);
            }

            ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString));
            return new Scenario(data, host, connectionString);
        }

        internal Task<HttpClient> SignedInAsync(SeededTenant tenant) => host.SignedInAsync(
            tenant.Broker.AccountId, tenant.Broker.MembershipId, tenant.Broker.OrganizationId);

        internal async Task<Guid> AddOpenCaseAsync(SeededTenant tenant)
        {
            CaseRecord record = NewDraftCase(tenant.Broker);
            record.State = "Open";
            await using CaseDbContext cases =
                CaseDbContext.Create(connectionString, TestTenant.For(tenant.Broker.TenantId));
            cases.Add(record);
            await cases.SaveChangesAsync(Cancel);
            return record.CaseId;
        }

        internal async Task AddDocumentRequestAsync(Guid caseId, Guid requestId, string description, DateTimeOffset createdAt)
        {
            Broker broker = data.A.Broker;
            await using DocDbContext documents = DocDbContext.Create(connectionString, TestTenant.For(broker.TenantId));
            documents.DocumentRequests.Add(new DocumentRequest
            {
                OwnerTenantId = broker.TenantId,
                CaseId = caseId,
                RequestId = requestId,
                State = "Open",
                CreatedAt = createdAt,
                CreatedByAccountId = broker.AccountId,
            });
            documents.DocumentRequestItems.Add(new DocumentRequestItem
            {
                OwnerTenantId = broker.TenantId,
                CaseId = caseId,
                RequestId = requestId,
                ItemId = Guid.NewGuid(),
                Position = 1,
                Description = description,
            });
            await documents.SaveChangesAsync(Cancel);
        }

        internal async Task<JsonElement> CaseAsync(HttpClient client, Guid caseId)
        {
            using HttpResponseMessage response = await client.GetAsync($"/api/cases/{caseId}", Cancel);
            return await ReadBodyAsync(response);
        }

        internal async Task<string> CaseETagAsync(HttpClient client, Guid caseId)
        {
            using HttpResponseMessage response = await client.GetAsync($"/api/cases/{caseId}", Cancel);
            return response.Headers.ETag!.Tag;
        }

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            await data.DisposeAsync();
        }
    }
}
