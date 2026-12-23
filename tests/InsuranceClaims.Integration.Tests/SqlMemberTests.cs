using System.Data.SqlTypes;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using InsuranceClaims.Host.Bootstrap;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Api;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The member API over HTTP on the real database, and the two Development commands that go with it.
/// The member of each synthetic brokerage is made its administrator by the test.
/// </summary>
[Collection(SqlSchemaCollection.Name)]
public sealed class SqlMemberTests(SqlSchemaFixture schema)
{
    private const string Members = "/api/members";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PlatformRoleGrantHistoryPagesStoredGrantsAndUsesOnlyMatchingAuditEvidence()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        Broker target = s.Data.A.Broker;
        Broker other = s.Data.B.Broker;
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (_, Guid membershipId) = await s.AddedAsync(admin, RoleTypes.Broker);
        string version = await ETagAsync(admin, membershipId);
        using HttpResponseMessage change = await admin.PutIfMatchAsync(
            $"{Members}/{membershipId}/roles", new { roles = new[] { RoleTypes.Assessor } }, version);
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);

        await using OrgDbContext org = OrgDbContext.Create(s.ConnectionString);
        MembershipRoleGrant[] written = await org.MembershipRoleGrants.AsNoTracking()
            .Where(x => x.OrganizationId == target.OrganizationId && x.MembershipId == membershipId).ToArrayAsync(Cancel);
        MembershipRoleGrant revoked = Assert.Single(written, x => x.GrantState == "Revoked");
        MembershipRoleGrant active = Assert.Single(written, x => x.GrantState == "Active");
        MembershipRoleGrant[] older = Enumerable.Range(0, 49).Select(index => new MembershipRoleGrant
        {
            OrganizationId = target.OrganizationId, MembershipId = membershipId, RoleGrantId = Guid.NewGuid(),
            RoleId = active.RoleId, GrantState = index == 0 ? "Suspended" : "Expired",
            EffectiveFrom = index == 0 ? null : Now,
            EffectiveUntil = index == 0 ? null : Now.AddDays(1),
        }).ToArray();
        org.AddRange(older);
        await using (var transaction = await org.Database.BeginTransactionAsync(Cancel))
        {
            await org.SaveChangesAsync(Cancel);
            await using var services = s.Host.Services.CreateAsyncScope();
            IAuditTrail audit = services.ServiceProvider.GetRequiredService<IAuditTrail>();
            await audit.AppendAsync(transaction.GetDbTransaction(),
                new AuditEffect("RoleGrant.Grant", other.AccountId, other.TenantId, other.OrganizationId, "RoleGrant", older[0].RoleGrantId)
                { AuditKind = "SecurityAdministration" }, Cancel);
            await audit.AppendAsync(transaction.GetDbTransaction(),
                new AuditEffect("Admin.GrantMemberAdministration", null, target.TenantId, target.OrganizationId, "RoleGrant", older[1].RoleGrantId)
                { AuditKind = "SecurityAdministration", ServiceActor = "MemberAdministrationCommand" }, Cancel);
            await transaction.CommitAsync(Cancel);
        }

        string path = $"{PlatformOrganizationAccess.Route}/{target.OrganizationId}/memberships/{membershipId}/role-grants";
        using HttpResponseMessage denied = await admin.GetAsync(path, Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        (Guid actor, _, HttpClient browser) = await SqlPlatformOrganizationTests.PlatformSignInAsync(s.Host, s.ConnectionString);
        using var platform = browser;
        using HttpResponseMessage mismatch = await platform.GetAsync(
            $"{PlatformOrganizationAccess.Route}/{other.OrganizationId}/memberships/{membershipId}/role-grants", Cancel);
        await AssertProblemAsync(mismatch, HttpStatusCode.NotFound, "resource_unavailable");
        using HttpResponseMessage missing = await platform.GetAsync(
            $"{PlatformOrganizationAccess.Route}/{target.OrganizationId}/memberships/{Guid.NewGuid()}/role-grants", Cancel);
        await AssertProblemAsync(missing, HttpStatusCode.NotFound, "resource_unavailable");

        using HttpResponseMessage first = await platform.GetAsync(path, Cancel);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True(first.Headers.CacheControl?.NoStore);
        JsonElement firstPage = await ReadBodyAsync(first);
        Assert.Equal(2, firstPage.GetProperty("nextPage").GetInt32());
        Assert.Equal(50, firstPage.GetProperty("items").GetArrayLength());
        using HttpResponseMessage second = await platform.GetAsync(path + "?page=2", Cancel);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        JsonElement secondPage = await ReadBodyAsync(second);
        Assert.Equal(JsonValueKind.Null, secondPage.GetProperty("nextPage").ValueKind);
        Assert.Single(secondPage.GetProperty("items").EnumerateArray());
        using HttpResponseMessage empty = await platform.GetAsync(path + "?page=3", Cancel);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Empty((await ReadBodyAsync(empty)).GetProperty("items").EnumerateArray());

        PlatformMembershipRoleGrant[] returned = firstPage.GetProperty("items").EnumerateArray()
            .Concat(secondPage.GetProperty("items").EnumerateArray())
            .Select(x => x.Deserialize<PlatformMembershipRoleGrant>(JsonSerializerOptions.Web)!).ToArray();
        MembershipRoleGrant[] expected = written.Concat(older)
            .OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => new SqlGuid(x.RoleGrantId)).ToArray();
        Assert.Equal(expected.Select(x => x.RoleGrantId), returned.Select(x => x.RoleGrantId));
        foreach ((MembershipRoleGrant recorded, PlatformMembershipRoleGrant item) in expected.Zip(returned))
        {
            Assert.Equal(membershipId, item.MembershipId);
            Assert.Equal(recorded.RoleId, item.RoleId);
            Assert.Equal(recorded.RoleId == active.RoleId ? RoleTypes.Assessor : RoleTypes.Broker, item.RoleTypeCode);
            Assert.Equal(recorded.GrantState, item.GrantState);
            Assert.Equal(recorded.EffectiveFrom, item.EffectiveFrom);
            Assert.Equal(recorded.EffectiveUntil, item.EffectiveUntil);
        }

        List<AuditEnvelope> changes = await s.Data.AuditAsync(s.Data.A);
        foreach (PlatformMembershipRoleGrant item in returned)
        {
            AuditEnvelope? grant = changes.SingleOrDefault(x => x.ResourceId == item.RoleGrantId && x.ActionCode == "RoleGrant.Grant");
            AuditEnvelope? revocation = changes.SingleOrDefault(x => x.ResourceId == item.RoleGrantId && x.ActionCode == "RoleGrant.Revoke");
            Assert.Equal(grant is null ? null : new RoleGrantAuditEvent(grant.OccurredAt, target.AccountId, null), item.GrantEvidence);
            Assert.Equal(revocation is null ? null : new RoleGrantAuditEvent(revocation.OccurredAt, target.AccountId, null), item.RevocationEvidence);
        }
        Assert.NotNull(Assert.Single(returned, x => x.RoleGrantId == revoked.RoleGrantId).RevocationEvidence);
        Assert.NotNull(Assert.Single(returned, x => x.RoleGrantId == active.RoleGrantId).GrantEvidence);

        await using AudDbContext observations = AudDbContext.Create(s.ConnectionString);
        AuditEnvelope[] reads = await observations.AuditEnvelopes.IgnoreQueryFilters()
            .Where(x => x.ActionCode == "PlatformOrganization.ListMembershipRoleGrants"
                && (x.ActorAccountId == actor || x.ResourceId == membershipId)).ToArrayAsync(Cancel);
        Assert.Equal(3, reads.Length);
        Assert.Equal(3, reads.Select(x => x.CorrelationId).Distinct().Count());
        Assert.All(reads, x =>
        {
            Assert.Equal(actor, x.ActorAccountId);
            Assert.Equal(target.TenantId, x.OwnerTenantId);
            Assert.Equal(membershipId, x.ResourceId);
            Assert.Equal("Membership", x.ResourceKind);
            Assert.Equal("B", x.EvidenceClass);
            Assert.Equal("SensitiveAccess", x.AuditKind);
        });
    }

    [Fact]
    public async Task AnAddedMember_HasTheRoles_CanWork_AndEveryGrantIsAudited()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        StaffAccount staff = await s.NewAccountAsync();

        using HttpResponseMessage added = await AddAsync(admin, staff.Login, RoleTypes.Operator, RoleTypes.Broker);

        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        JsonElement body = await ReadBodyAsync(added);
        Guid membershipId = body.GetProperty("membershipId").GetGuid();
        Assert.Equal($"{Members}/{membershipId}", added.Headers.Location!.OriginalString);
        Assert.NotNull(added.Headers.ETag);
        Assert.Equal(staff.Login, body.GetProperty("loginIdentifier").GetString());
        Assert.Equal("Active", body.GetProperty("state").GetString());
        Assert.Equal([RoleTypes.Broker, RoleTypes.Operator], Roles(body));
        Assert.DoesNotContain("password", body.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("phone", body.GetRawText(), StringComparison.OrdinalIgnoreCase);

        using HttpResponseMessage one = await admin.GetAsync($"{Members}/{membershipId}", Cancel);
        Assert.Equal(added.Headers.ETag, one.Headers.ETag);
        JsonElement actions = (await ReadBodyAsync(one)).GetProperty("actions");
        Assert.True(actions.GetProperty("canChangeRoles").GetBoolean());
        Assert.True(actions.GetProperty("canDeactivate").GetBoolean());
        using HttpResponseMessage list = await admin.GetAsync(Members, Cancel);
        JsonElement listed = await ReadBodyAsync(list);
        Assert.True(listed.GetProperty("canAdd").GetBoolean());
        Assert.Equal(2, listed.GetProperty("total").GetInt32());
        Assert.Contains(
            listed.GetProperty("items").EnumerateArray(),
            x => x.GetProperty("membershipId").GetGuid() == membershipId);

        using HttpClient member = await s.MemberAsync(s.Data.A, staff, membershipId);
        using HttpResponseMessage cases = await member.GetAsync("/api/cases", Cancel);
        using HttpResponseMessage members = await member.GetAsync(Members, Cancel);
        Assert.Equal(HttpStatusCode.OK, cases.StatusCode);
        await AssertProblemAsync(members, HttpStatusCode.Forbidden, "permission_denied");

        // These are all the records of the administrator, whose own sign-in is one of them. Only that
        // is left out, so that any other record, expected or not, still has to be in the list.
        List<AuditEnvelope> audit = [.. (await s.Data.AuditAsync(s.Data.A))
            .Where(x => x.ActionCode != "Session.SignIn")];
        Assert.Equal(
            ["Member.Add", "RoleGrant.Grant", "RoleGrant.Grant"],
            audit.Select(x => x.ActionCode).Order(StringComparer.Ordinal));
        Assert.All(audit, x =>
        {
            Assert.Equal("A", x.EvidenceClass);
            Assert.Equal("SecurityAdministration", x.AuditKind);
            Assert.Equal(s.Data.A.Broker.TenantId, x.OwnerTenantId);
            Assert.Equal(s.Data.A.Broker.OrganizationId, x.ActingOrganizationId);
        });
    }

    [Fact]
    public async Task AnAssessor_IsAMember_WithoutAnyCaseAccess()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (StaffAccount staff, Guid membershipId) = await s.AddedAsync(admin, RoleTypes.Assessor);
        using HttpClient member = await s.MemberAsync(s.Data.A, staff, membershipId);

        using HttpResponseMessage cases = await member.GetAsync("/api/cases", Cancel);

        await AssertProblemAsync(cases, HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    public async Task AdditionRepeatedWithItsKey_AddsOnce_AndTheKeyWithOtherContentIsAConflict()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        StaffAccount staff = await s.NewAccountAsync();
        string key = Guid.NewGuid().ToString();
        object request = new { loginIdentifier = staff.Login, roles = new[] { RoleTypes.Broker } };

        using HttpResponseMessage first = await admin.PostWithKeyAsync(Members, request, key);
        using HttpResponseMessage again = await admin.PostWithKeyAsync(Members, request, key);
        using HttpResponseMessage other = await admin.PostWithKeyAsync(
            Members, new { loginIdentifier = staff.Login, roles = new[] { RoleTypes.Operator } }, key);

        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        Assert.Equal("true", Assert.Single(again.Headers.GetValues("Idempotency-Replayed")));
        Assert.Equal(first.Headers.ETag, again.Headers.ETag);
        Assert.Equal(
            (await ReadBodyAsync(first)).GetProperty("membershipId").GetGuid(),
            (await ReadBodyAsync(again)).GetProperty("membershipId").GetGuid());
        await AssertProblemAsync(other, HttpStatusCode.Conflict, "idempotency_conflict");
        Assert.Single(await s.MembershipsAsync(staff.AccountId));
        Assert.Single(await s.Data.AuditAsync(s.Data.A), x => x.ActionCode == "Member.Add");
    }

    [Fact]
    public async Task TwoAdditionsOfOneAccountAtOnce_MakeOneMembership()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        StaffAccount staff = await s.NewAccountAsync();

        HttpResponseMessage[] responses = await Task.WhenAll(
            AddAsync(admin, staff.Login, RoleTypes.Broker), AddAsync(admin, staff.Login, RoleTypes.Broker));

        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.Conflict], responses.Select(x => x.StatusCode).Order());
        await AssertProblemAsync(
            responses.Single(x => x.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict,
            "membership_exists");
        Assert.Single(await s.MembershipsAsync(staff.AccountId));
        foreach (HttpResponseMessage response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task AnAccountThatCannotBeAdded_IsRefused_WithOneAnswer_AndTheRefusalIsRecorded()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        StaffAccount own = await s.LoginForAsync(s.Data.A.Broker.AccountId);
        StaffAccount suspended = await s.NewAccountAsync(accountStatus: "Suspended");
        (StaffAccount existing, _) = await s.AddedAsync(admin, RoleTypes.Broker);

        using HttpResponseMessage unknown = await AddAsync(admin, "nobody@example.invalid", RoleTypes.Broker);
        using HttpResponseMessage inactive = await AddAsync(admin, suspended.Login, RoleTypes.Broker);
        using HttpResponseMessage self = await AddAsync(admin, own.Login, RoleTypes.Broker);
        using HttpResponseMessage twice = await AddAsync(admin, existing.Login, RoleTypes.Operator);

        await AssertProblemAsync(unknown, HttpStatusCode.UnprocessableEntity, "account_not_eligible");
        await AssertProblemAsync(inactive, HttpStatusCode.UnprocessableEntity, "account_not_eligible");
        await AssertProblemAsync(self, HttpStatusCode.Forbidden, "own_membership_change_refused");
        await AssertProblemAsync(twice, HttpStatusCode.Conflict, "membership_exists");
        Assert.Empty(await s.MembershipsAsync(suspended.AccountId));
        Assert.Equal(
            ["account_not_eligible", "account_not_eligible", "membership_exists", "own_membership_change_refused"],
            (await s.Data.AuditAsync(s.Data.A))
                .Where(x => x.EvidenceClass == "C").Select(x => x.OutcomeCode!).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("synthetic@example.invalid", new[] { "BrokerageAdmin" })]
    [InlineData("synthetic@example.invalid", new[] { "InsuranceClaimsOperator" })]
    [InlineData("synthetic@example.invalid", new string[0])]
    [InlineData("", new[] { "Broker" })]
    [InlineData("two words", new[] { "Broker" })]
    public async Task AnInvalidAddition_Is400(string login, string[] roles)
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);

        using HttpResponseMessage response = await AddAsync(admin, login, roles);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_request");
    }

    [Fact]
    public async Task ChangingRoles_NeedsTheCurrentVersion_TakesEffectAtOnce_AndIsAudited()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (StaffAccount staff, Guid membershipId) = await s.AddedAsync(admin, RoleTypes.Broker);
        using HttpClient member = await s.MemberAsync(s.Data.A, staff, membershipId);
        string roles = $"{Members}/{membershipId}/roles";
        string read = await ETagAsync(admin, membershipId);
        using HttpResponseMessage before = await member.GetAsync("/api/cases", Cancel);

        using HttpResponseMessage without = await admin.PutAsJsonAsync(
            roles, new { roles = new[] { RoleTypes.Assessor } }, Cancel);
        using HttpResponseMessage changed = await admin.PutIfMatchAsync(
            roles, new { roles = new[] { RoleTypes.Assessor } }, read);
        using HttpResponseMessage stale = await admin.PutIfMatchAsync(
            roles, new { roles = new[] { RoleTypes.Broker } }, read);
        using HttpResponseMessage after = await member.GetAsync("/api/cases", Cancel);

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        await AssertProblemAsync(without, HttpStatusCode.PreconditionRequired, "precondition_required");
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal([RoleTypes.Assessor], Roles(await ReadBodyAsync(changed)));
        Assert.NotEqual(read, changed.Headers.ETag!.ToString());
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");
        await AssertProblemAsync(after, HttpStatusCode.Forbidden, "permission_denied");

        using HttpResponseMessage emptied = await admin.PutIfMatchAsync(
            roles, new { roles = Array.Empty<string>() }, changed.Headers.ETag.ToString());
        Assert.Equal(HttpStatusCode.OK, emptied.StatusCode);
        Assert.Empty(Roles(await ReadBodyAsync(emptied)));
        // With no role at all the second factor cannot be ruled out, so the password session is not enough.
        using HttpResponseMessage none = await member.GetAsync("/api/cases", Cancel);
        await AssertProblemAsync(none, HttpStatusCode.Forbidden, "mfa_required");

        List<AuditEnvelope> audit = await s.Data.AuditAsync(s.Data.A);
        Assert.Equal(2, audit.Count(x => x.ActionCode == "Member.ChangeRoles"));
        Assert.Equal(2, audit.Count(x => x.ActionCode == "RoleGrant.Revoke"));
        Assert.Equal(2, audit.Count(x => x.ActionCode == "RoleGrant.Grant"));
    }

    [Fact]
    public async Task Deactivating_CutsTheMemberOffAtOnce_RevokesTheRoles_AndIsFinal()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (StaffAccount staff, Guid membershipId) = await s.AddedAsync(admin, RoleTypes.Broker);
        using HttpClient member = await s.MemberAsync(s.Data.A, staff, membershipId);
        string deactivate = $"{Members}/{membershipId}/deactivate";
        using HttpResponseMessage before = await member.GetAsync("/api/cases", Cancel);

        using HttpResponseMessage done = await admin.PostIfMatchAsync(
            deactivate, await ETagAsync(admin, membershipId));
        using HttpResponseMessage after = await member.GetAsync("/api/cases", Cancel);

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        JsonElement body = await ReadBodyAsync(done);
        Assert.Equal("Inactive", body.GetProperty("state").GetString());
        Assert.Empty(Roles(body));
        // The session ends with the membership, not only the access.
        await AssertProblemAsync(after, HttpStatusCode.Unauthorized, "authentication_required");
        await using (OrgDbContext org = OrgDbContext.Create(s.ConnectionString))
        {
            Assert.All(
                await org.MembershipRoleGrants.AsNoTracking()
                    .Where(x => x.MembershipId == membershipId).ToListAsync(Cancel),
                x => Assert.Equal("Revoked", x.GrantState));
        }

        string version = done.Headers.ETag!.ToString();
        using HttpResponseMessage again = await admin.PostIfMatchAsync(deactivate, version);
        using HttpResponseMessage newRoles = await admin.PutIfMatchAsync(
            $"{Members}/{membershipId}/roles", new { roles = new[] { RoleTypes.Broker } }, version);
        using HttpResponseMessage readded = await AddAsync(admin, staff.Login, RoleTypes.Broker);
        await AssertProblemAsync(again, HttpStatusCode.Conflict, "membership_not_active");
        await AssertProblemAsync(newRoles, HttpStatusCode.Conflict, "membership_not_active");
        await AssertProblemAsync(readded, HttpStatusCode.Conflict, "membership_exists");

        List<AuditEnvelope> audit = await s.Data.AuditAsync(s.Data.A);
        Assert.Single(audit, x => x.ActionCode == "Member.Deactivate" && x.EvidenceClass == "A");
        Assert.Single(audit, x => x.ActionCode == "RoleGrant.Revoke");
    }

    [Fact]
    public async Task OnesOwnMembership_AndAnAdministrators_CannotBeChanged()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        (StaffAccount _, Guid otherId) = await s.AddedAsync(admin, RoleTypes.Broker);
        await s.Data.GrantRoleAsync(
            s.Data.A.Broker with { MembershipId = otherId }, RoleTypes.BrokerageAdmin);
        Guid ownId = s.Data.A.Broker.MembershipId;
        object roles = new { roles = Array.Empty<string>() };

        foreach ((Guid id, HttpStatusCode status, string code) in new[]
        {
            (ownId, HttpStatusCode.Forbidden, "own_membership_change_refused"),
            (otherId, HttpStatusCode.Conflict, "administrator_change_not_supported"),
        })
        {
            using HttpResponseMessage detail = await admin.GetAsync($"{Members}/{id}", Cancel);
            JsonElement actions = (await ReadBodyAsync(detail)).GetProperty("actions");
            Assert.False(actions.GetProperty("canChangeRoles").GetBoolean());
            Assert.False(actions.GetProperty("canDeactivate").GetBoolean());
            string version = detail.Headers.ETag!.ToString();
            using HttpResponseMessage changed = await admin.PutIfMatchAsync($"{Members}/{id}/roles", roles, version);
            using HttpResponseMessage ended = await admin.PostIfMatchAsync($"{Members}/{id}/deactivate", version);

            await AssertProblemAsync(changed, status, code);
            await AssertProblemAsync(ended, status, code);
            Assert.Equal(version, await ETagAsync(admin, id));
        }
    }

    [Fact]
    public async Task AnotherBrokerage_NeitherSeesNorChangesTheMember()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient asA = await s.AdministratorAsync(s.Data.A);
        using HttpClient asB = await s.AdministratorAsync(s.Data.B);
        (StaffAccount _, Guid membershipId) = await s.AddedAsync(asA, RoleTypes.Broker);
        string version = await ETagAsync(asA, membershipId);

        using HttpResponseMessage one = await asB.GetAsync($"{Members}/{membershipId}", Cancel);
        using HttpResponseMessage changed = await asB.PutIfMatchAsync(
            $"{Members}/{membershipId}/roles", new { roles = Array.Empty<string>() }, version);
        using HttpResponseMessage ended = await asB.PostIfMatchAsync(
            $"{Members}/{membershipId}/deactivate", version);
        using HttpResponseMessage list = await asB.GetAsync(Members, Cancel);

        foreach (HttpResponseMessage response in new[] { one, changed, ended })
        {
            await AssertProblemAsync(response, HttpStatusCode.NotFound, "member_not_found");
        }

        JsonElement item = Assert.Single((await ReadBodyAsync(list)).GetProperty("items").EnumerateArray());
        Assert.Equal(s.Data.B.Broker.MembershipId, item.GetProperty("membershipId").GetGuid());
        Assert.Equal(version, await ETagAsync(asA, membershipId));
    }

    [Fact]
    public async Task EachOperation_NeedsItsOwnRight_AndTheSecondFactor()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.BrokerageAdmin, TenantOperations.ReadMembers);
        using HttpClient reader = await s.SignedInAsync(s.Data.A.Broker, AuthLevels.Mfa);
        using HttpClient passwordOnly = await s.SignedInAsync(s.Data.A.Broker, AuthLevels.Password);
        string own = $"{Members}/{s.Data.A.Broker.MembershipId}";

        using HttpResponseMessage weak = await passwordOnly.GetAsync(Members, Cancel);
        using HttpResponseMessage list = await reader.GetAsync(Members, Cancel);
        using HttpResponseMessage add = await AddAsync(reader, "synthetic@example.invalid", RoleTypes.Broker);
        using HttpResponseMessage change = await reader.PutIfMatchAsync(
            $"{own}/roles", new { roles = Array.Empty<string>() }, "\"x\"");
        using HttpResponseMessage end = await reader.PostIfMatchAsync($"{own}/deactivate", "\"x\"");

        await AssertProblemAsync(weak, HttpStatusCode.Forbidden, "mfa_required");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.False((await ReadBodyAsync(list)).GetProperty("canAdd").GetBoolean());
        foreach (HttpResponseMessage response in new[] { add, change, end })
        {
            await AssertProblemAsync(response, HttpStatusCode.Forbidden, "permission_denied");
        }

        // Managing members is not enough to add one, which also gives roles.
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.BrokerageAdmin, TenantOperations.ManageMembers);
        using HttpResponseMessage stillNot = await AddAsync(reader, "synthetic@example.invalid", RoleTypes.Broker);
        await AssertProblemAsync(stillNot, HttpStatusCode.Forbidden, "permission_denied");
        using HttpResponseMessage partial = await reader.GetAsync(Members, Cancel);
        Assert.False((await ReadBodyAsync(partial)).GetProperty("canAdd").GetBoolean());
    }

    [Fact]
    public async Task TheList_IsPaged_AndRejectsAPageOutOfRange()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        await s.AddedAsync(admin, RoleTypes.Broker);

        using HttpResponseMessage second = await admin.GetAsync($"{Members}?page=2&pageSize=1", Cancel);
        using HttpResponseMessage tooLarge = await admin.GetAsync($"{Members}?pageSize=101", Cancel);
        using HttpResponseMessage zero = await admin.GetAsync($"{Members}?page=0", Cancel);

        JsonElement body = await ReadBodyAsync(second);
        Assert.Equal(2, body.GetProperty("total").GetInt32());
        Assert.Single(body.GetProperty("items").EnumerateArray());
        await AssertProblemAsync(tooLarge, HttpStatusCode.BadRequest, "invalid_request");
        await AssertProblemAsync(zero, HttpStatusCode.BadRequest, "invalid_request");
    }

    [Fact]
    public async Task TheGrantCommand_GivesAnExistingAdministratorTheRights_Once_WithOneAuditRecord()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        // An administrator as the bootstrap command made one before it gave these rights.
        await s.Data.GrantRoleAsync(s.Data.A.Broker, RoleTypes.BrokerageAdmin);
        StaffAccount admin = await s.LoginForAsync(s.Data.A.Broker.AccountId);
        using HttpClient client = await s.SignedInAsync(s.Data.A.Broker, AuthLevels.Mfa);
        using HttpResponseMessage before = await client.GetAsync(Members, Cancel);
        await using BootstrapHost development = await BootstrapHost.StartAsync(s.ConnectionString);

        MemberAdministrationResult first = await s.GrantCommandAsync(development, admin.Login);
        MemberAdministrationResult second = await s.GrantCommandAsync(development, admin.Login);
        using HttpResponseMessage after = await client.GetAsync(Members, Cancel);

        await AssertProblemAsync(before, HttpStatusCode.Forbidden, "permission_denied");
        Assert.Equal(MemberAdministrationResult.Granted, first);
        Assert.Equal(MemberAdministrationResult.AlreadyHeld, second);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        AuditEnvelope record = Assert.Single(
            await s.TenantAuditAsync(s.Data.A), x => x.ActionCode == "Admin.GrantMemberAdministration");
        Assert.Equal("A", record.EvidenceClass);
        Assert.Null(record.ActorAccountId);
        Assert.Equal("MemberAdministrationCommand", record.ServiceActor);
    }

    [Fact]
    public async Task TheGrantCommand_ForSomeoneWhoIsNoAdministrator_ChangesNothing()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        StaffAccount broker = await s.LoginForAsync(s.Data.A.Broker.AccountId);
        await using BootstrapHost development = await BootstrapHost.StartAsync(s.ConnectionString);

        MemberAdministrationResult result = await s.GrantCommandAsync(development, broker.Login);

        Assert.Equal(MemberAdministrationResult.Cancelled, result);
        await using OrgDbContext org = OrgDbContext.Create(s.ConnectionString);
        Assert.DoesNotContain(
            await org.Permissions.AsNoTracking()
                .Where(x => x.OrganizationId == s.Data.A.Broker.OrganizationId).ToListAsync(Cancel),
            x => x.OperationCode == TenantOperations.ReadMembers.Code);
        Assert.Empty(await s.TenantAuditAsync(s.Data.A));
    }

    [Fact]
    public async Task AnAccountFromTheCreateCommand_CanBeAdded_AndItsSecretsAreNowhereInClear()
    {
        await using Scenario s = await Scenario.StartAsync(schema);
        using HttpClient admin = await s.AdministratorAsync(s.Data.A);
        await using BootstrapHost development = await BootstrapHost.StartAsync(s.ConnectionString);
        string login = $"staff-{Guid.NewGuid():N}@example.invalid";
        string password = $"Synthetic-{Guid.NewGuid():N}";
        string phone = $"0900{Random.Shared.Next(1_000_000, 9_999_999)}";

        (StaffAccountResult result, ScriptedConsole person) =
            await s.CreateCommandAsync(development, login, password, phone);
        (StaffAccountResult again, ScriptedConsole repeated) =
            await s.CreateCommandAsync(development, login, password, phone);

        Assert.Equal(StaffAccountResult.Created, result);
        Assert.Equal(StaffAccountResult.Cancelled, again);
        Assert.DoesNotContain("Password", repeated.Asked);
        Guid accountId = await s.AccountOfAsync(login);
        using HttpResponseMessage added = await AddAsync(admin, login, RoleTypes.Operator);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);

        AuditEnvelope record = Assert.Single(await s.AuditOfAsync(accountId));
        Assert.Equal("Staff.CreateAccount", record.ActionCode);
        Assert.Equal("StaffAccountCommand", record.ServiceActor);
        foreach (string written in (string[])
            [person.Output, development.DevOutput, development.Api.Logs.All, JsonSerializer.Serialize(record)])
        {
            Assert.DoesNotContain(password, written, StringComparison.Ordinal);
            Assert.DoesNotContain(phone, written, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(development.LatestCode, person.Output, StringComparison.Ordinal);
    }

    private static Task<HttpResponseMessage> AddAsync(HttpClient client, string login, params string[] roles) =>
        client.PostWithKeyAsync(Members, new { loginIdentifier = login, roles }, Guid.NewGuid().ToString());

    private static async Task<string> ETagAsync(HttpClient client, Guid membershipId)
    {
        using HttpResponseMessage response = await client.GetAsync($"{Members}/{membershipId}", Cancel);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response.Headers.ETag!.ToString();
    }

    private static string[] Roles(JsonElement member) =>
        [.. member.GetProperty("roles").EnumerateArray().Select(x => x.GetString()!)];

    private sealed record StaffAccount(Guid AccountId, string Login);

    /// <summary>Two brokerages, the API over the test database, and the accounts a test adds.</summary>
    private sealed class Scenario : IAsyncDisposable
    {
        private readonly List<Guid> accounts = [];

        private Scenario(string connectionString, TwoTenants data, ApiTestHost host)
        {
            ConnectionString = connectionString;
            Data = data;
            Host = host;
        }

        internal string ConnectionString { get; }

        internal TwoTenants Data { get; }

        internal ApiTestHost Host { get; }

        internal static async Task<Scenario> StartAsync(SqlSchemaFixture schema)
        {
            string connectionString = schema.RequireConnectionString();
            TwoTenants data = await TwoTenants.SeedAsync(connectionString);
            return new Scenario(connectionString, data, await ApiTestHost.StartAsync(connectionString));
        }

        internal Task<HttpClient> SignedInAsync(Broker broker, string authLevel) =>
            Host.SignedInAsync(broker.AccountId, broker.MembershipId, broker.OrganizationId, authLevel);

        /// <summary>Makes the seeded member an administrator with every right over members.</summary>
        internal async Task<HttpClient> AdministratorAsync(SeededTenant tenant)
        {
            await Data.GrantRoleAsync(
                tenant.Broker, RoleTypes.BrokerageAdmin,
                TenantOperations.ReadMembers, TenantOperations.ManageMembers, TenantOperations.AssignRoles);
            return await SignedInAsync(tenant.Broker, AuthLevels.Mfa);
        }

        internal Task<HttpClient> MemberAsync(SeededTenant tenant, StaffAccount staff, Guid membershipId) =>
            Host.SignedInAsync(staff.AccountId, membershipId, tenant.Broker.OrganizationId, AuthLevels.Password);

        internal async Task<(StaffAccount Staff, Guid MembershipId)> AddedAsync(
            HttpClient admin, params string[] roles)
        {
            StaffAccount staff = await NewAccountAsync();
            using HttpResponseMessage response = await AddAsync(admin, staff.Login, roles);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (staff, (await ReadBodyAsync(response)).GetProperty("membershipId").GetGuid());
        }

        internal async Task<StaffAccount> NewAccountAsync(string accountStatus = "Active")
        {
            Account account = new()
            {
                AccountId = Guid.NewGuid(),
                AccountStatus = accountStatus,
                SecurityGeneration = 1,
                CreatedAt = Now,
            };
            await using (IamDbContext iam = IamDbContext.Create(ConnectionString))
            {
                iam.Add(account);
                await iam.SaveChangesAsync(Cancel);
            }

            accounts.Add(account.AccountId);
            return await LoginForAsync(account.AccountId);
        }

        internal async Task<StaffAccount> LoginForAsync(Guid accountId)
        {
            StaffAccount staff = new(accountId, $"member-{Guid.NewGuid():N}@example.invalid");
            await using IamDbContext iam = IamDbContext.Create(ConnectionString);
            iam.Add(new StaffCredential
            {
                StaffCredentialId = Guid.NewGuid(),
                AccountId = accountId,
                LoginIdentifierKey = staff.Login,
                CredentialState = "Active",
                PasswordVerifier = "synthetic-verifier-that-matches-no-password",
                FactorVersion = 1,
                ChangedAt = Now,
            });
            await iam.SaveChangesAsync(Cancel);
            return staff;
        }

        internal async Task<Guid> AccountOfAsync(string login)
        {
            await using IamDbContext iam = IamDbContext.Create(ConnectionString);
            Guid accountId = await iam.StaffCredentials.AsNoTracking()
                .Where(x => x.LoginIdentifierKey == login).Select(x => x.AccountId).SingleAsync(Cancel);
            accounts.Add(accountId);
            return accountId;
        }

        internal async Task<List<Membership>> MembershipsAsync(Guid accountId)
        {
            await using OrgDbContext org = OrgDbContext.Create(ConnectionString);
            return await org.Memberships.AsNoTracking().Where(x => x.AccountId == accountId).ToListAsync(Cancel);
        }

        internal async Task<List<AuditEnvelope>> TenantAuditAsync(SeededTenant tenant)
        {
            await using AudDbContext audit = AudDbContext.Create(ConnectionString);
            return await audit.AuditEnvelopes.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.OwnerTenantId == tenant.Broker.TenantId).ToListAsync(Cancel);
        }

        internal async Task<List<AuditEnvelope>> AuditOfAsync(Guid resourceId)
        {
            await using AudDbContext audit = AudDbContext.Create(ConnectionString);
            return await audit.AuditEnvelopes.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.ResourceId == resourceId).ToListAsync(Cancel);
        }

        internal async Task<MemberAdministrationResult> GrantCommandAsync(BootstrapHost host, string login)
        {
            ScriptedConsole person = new(new()
            {
                ["Type the database name to continue"] = DatabaseName,
                ["Administrator login"] = login,
            });
            await using AsyncServiceScope scope = host.Api.Services.CreateAsyncScope();
            return await ActivatorUtilities.CreateInstance<MemberAdministrationCommand>(scope.ServiceProvider)
                .RunAsync(person, Cancel);
        }

        internal async Task<(StaffAccountResult Result, ScriptedConsole Person)> CreateCommandAsync(
            BootstrapHost host, string login, string password, string phone)
        {
            ScriptedConsole person = new(new()
            {
                ["Type the database name to continue"] = DatabaseName,
                ["Staff login (for example an email address)"] = login,
                ["Password"] = password,
                ["Password again"] = password,
                ["Mobile number"] = phone,
            })
            {
                Code = () => host.LatestCode,
            };
            await using AsyncServiceScope scope = host.Api.Services.CreateAsyncScope();
            StaffAccountResult result = await ActivatorUtilities
                .CreateInstance<StaffAccountCommand>(scope.ServiceProvider)
                .RunAsync(person, Cancel);
            return (result, person);
        }

        private string DatabaseName => new SqlConnectionStringBuilder(ConnectionString).InitialCatalog;

        public async ValueTask DisposeAsync()
        {
            await Host.DisposeAsync();
            // Removes the memberships first, then the accounts added here can go.
            await Data.DisposeAsync();

            const string Delete =
                """
                DELETE dbo.Iam_ReferenceSession WHERE AccountId = @account;
                DELETE dbo.Iam_StaffCredential WHERE AccountId = @account;
                DELETE dbo.Iam_PhoneCredential WHERE AccountId = @account;
                DELETE dbo.Iam_Account WHERE AccountId = @account;
                """;
            await using SqlConnection connection = new(ConnectionString);
            await connection.OpenAsync(CancellationToken.None);
            foreach (Guid account in accounts)
            {
                await using SqlCommand command = new(Delete, connection);
                command.Parameters.AddWithValue("@account", account);
                await command.ExecuteNonQueryAsync(CancellationToken.None);
            }
        }
    }
}
