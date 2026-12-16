using System.Data.SqlTypes;
using System.Net;
using System.Text.Json;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Org.Api;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlPlatformAccountDirectoryTests(SqlSchemaFixture schema)
{
    private const string AccountsPath = "/api/platform/accounts";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task StaffAccountDirectoryPagesUniqueStaffAccountsAndAuditsEachRead()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        await using IamDbContext iam = IamDbContext.Create(connection);
        DateTimeOffset now = host.Clock.GetUtcNow();
        Account[] seeds = Enumerable.Range(0, 51).Select(index => new Account
        {
            AccountId = Guid.NewGuid(), AccountStatus = index == 0 ? "Inactive" : "Active",
            SecurityGeneration = 1, CreatedAt = now,
        }).ToArray();
        Guid[] ids = [.. seeds.Select(x => x.AccountId)];
        try
        {
            iam.AddRange(seeds);
            iam.AddRange(seeds.Select(account => Credential(account.AccountId, $"z-{account.AccountId:N}@example.invalid",
                now, account.AccountStatus == "Inactive")));
            string preferred = $"a-{ids[1]:N}@example.invalid";
            iam.Add(Credential(ids[1], preferred, now));
            await iam.SaveChangesAsync(Cancel);

            (Guid actor, _, HttpClient browser) = await SqlPlatformOrganizationTests.PlatformSignInAsync(host, connection);
            using var platform = browser;
            int count = await iam.Accounts.CountAsync(
                account => iam.StaffCredentials.Any(credential => credential.AccountId == account.AccountId), Cancel);
            int pages = (count + 49) / 50;
            List<PlatformStaffAccount> listed = [];
            for (int page = 1; page <= pages; page++)
            {
                using HttpResponseMessage response = await platform.GetAsync($"{AccountsPath}?page={page}", Cancel);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.True(response.Headers.CacheControl?.NoStore);
                JsonElement body = await ReadBodyAsync(response);
                JsonElement items = body.GetProperty("items");
                Assert.Equal(Math.Min(50, count - listed.Count), items.GetArrayLength());
                foreach (JsonElement item in items.EnumerateArray())
                {
                    Assert.Equal(3, item.EnumerateObject().Count());
                    listed.Add(item.Deserialize<PlatformStaffAccount>(JsonSerializerOptions.Web)!);
                }
                JsonElement next = body.GetProperty("nextPage");
                Assert.Equal(page < pages ? page + 1 : (int?)null, next.ValueKind == JsonValueKind.Null ? null : next.GetInt32());
            }

            Guid[] orderedIds = [.. listed.Select(x => x.AccountId)];
            Assert.Equal(count, orderedIds.Distinct().Count());
            Assert.Equal(orderedIds.OrderBy(x => new SqlGuid(x)), orderedIds);
            Assert.All(ids, id => Assert.Contains(id, orderedIds));
            Assert.DoesNotContain(data.A.Broker.AccountId, orderedIds);
            PlatformStaffAccount revoked = Assert.Single(listed, x => x.AccountId == ids[0]);
            Assert.Equal("Inactive", revoked.AccountStatus);
            Assert.Null(revoked.LoginIdentifier);
            Assert.Equal(preferred, Assert.Single(listed, x => x.AccountId == ids[1]).LoginIdentifier);
            await AssertReadAuditAsync(connection, actor, "PlatformAccount.List", "StaffAccountDirectory", Guid.Empty, pages);
        }
        finally
        {
            await iam.StaffCredentials.Where(x => ids.Contains(x.AccountId)).ExecuteDeleteAsync(CancellationToken.None);
            await iam.Accounts.Where(x => ids.Contains(x.AccountId)).ExecuteDeleteAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task AccountMembershipDirectoryPagesOnlyTheRequestedStaffAccountsMembershipsAcrossOrganizations()
    {
        string connection = schema.RequireConnectionString();
        await using TwoTenants data = await TwoTenants.SeedAsync(connection);
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        await using IamDbContext iam = IamDbContext.Create(connection);
        await using OrgDbContext org = OrgDbContext.Create(connection);
        Broker target = data.A.Broker;
        Broker other = data.B.Broker;
        DateTimeOffset now = host.Clock.GetUtcNow();
        string login = $"directory-{target.AccountId:N}@example.invalid";
        iam.Add(Credential(target.AccountId, login, now));
        await iam.SaveChangesAsync(Cancel);

        Membership[] added = Enumerable.Range(0, 50).Select(index => new Membership
        {
            MembershipId = Guid.NewGuid(), AccountId = target.AccountId, OrganizationId = other.OrganizationId,
            MembershipState = index == 0 ? "Active" : "Inactive",
            EffectiveFrom = index == 0 ? now.AddDays(-1) : now.AddDays(-4),
            EffectiveUntil = index == 0 ? null : now.AddDays(-3),
        }).ToArray();
        org.AddRange(added);
        await org.SaveChangesAsync(Cancel);
        Broker otherMembership = new(target.AccountId, other.OrganizationId, other.TenantId, added[0].MembershipId);
        await data.GrantRoleAsync(otherMembership, RoleTypes.Operator);
        await data.RevokeRolesAsync(otherMembership);
        await data.GrantRoleAsync(otherMembership, RoleTypes.Assessor);
        await data.GrantRoleAsync(other, RoleTypes.Operator);

        string path = $"{AccountsPath}/{target.AccountId}/memberships";
        (Guid actor, _, HttpClient browser) = await SqlPlatformOrganizationTests.PlatformSignInAsync(host, connection);
        using var platform = browser;
        using HttpResponseMessage first = await platform.GetAsync(path, Cancel);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True(first.Headers.CacheControl?.NoStore);
        JsonElement firstPage = await ReadBodyAsync(first);
        PlatformStaffAccount account = firstPage.GetProperty("account").Deserialize<PlatformStaffAccount>(JsonSerializerOptions.Web)!;
        Assert.Equal(target.AccountId, account.AccountId);
        Assert.Equal("Active", account.AccountStatus);
        Assert.Equal(login, account.LoginIdentifier);
        Assert.Equal(2, firstPage.GetProperty("nextPage").GetInt32());
        Assert.Equal(50, firstPage.GetProperty("items").GetArrayLength());

        using HttpResponseMessage second = await platform.GetAsync(path + "?page=2", Cancel);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        JsonElement secondPage = await ReadBodyAsync(second);
        Assert.Equal(JsonValueKind.Null, secondPage.GetProperty("nextPage").ValueKind);
        Assert.Single(secondPage.GetProperty("items").EnumerateArray());
        PlatformAccountMembership[] listed = [.. firstPage.GetProperty("items").EnumerateArray()
            .Concat(secondPage.GetProperty("items").EnumerateArray())
            .Select(x => x.Deserialize<PlatformAccountMembership>(JsonSerializerOptions.Web)!)];

        Membership original = await org.Memberships.AsNoTracking().SingleAsync(x => x.MembershipId == target.MembershipId, Cancel);
        Membership[] expected = [.. added.Append(original).OrderBy(x => x.EffectiveFrom).ThenBy(x => new SqlGuid(x.MembershipId))];
        Assert.Equal(expected.Select(x => x.MembershipId), listed.Select(x => x.MembershipId));
        foreach ((Membership stored, PlatformAccountMembership item) in expected.Zip(listed))
        {
            Assert.Equal(stored.OrganizationId, item.OrganizationId);
            Assert.Equal("Brokerage", item.OrganizationType);
            Assert.Equal(stored.MembershipState, item.State);
            Assert.Equal(stored.EffectiveFrom, item.EffectiveFrom);
            Assert.Equal(stored.EffectiveUntil, item.EffectiveUntil);
        }
        Assert.Equal(RoleTypes.Broker, Assert.Single(Assert.Single(listed, x => x.MembershipId == target.MembershipId).Roles));
        Assert.Equal(RoleTypes.Assessor, Assert.Single(Assert.Single(listed, x => x.MembershipId == otherMembership.MembershipId).Roles));
        Assert.All(listed.Where(x => x.State == "Inactive"), x => Assert.Empty(x.Roles));
        Assert.DoesNotContain(listed, x => x.MembershipId == other.MembershipId);

        foreach (Guid id in new[] { other.AccountId, Guid.NewGuid() })
        {
            using HttpResponseMessage unavailable = await platform.GetAsync($"{AccountsPath}/{id}/memberships", Cancel);
            await AssertProblemAsync(unavailable, HttpStatusCode.NotFound, "resource_unavailable");
        }
        await AssertReadAuditAsync(connection, actor, "PlatformAccount.ListMemberships", "Account", target.AccountId, 2);
    }

    private static StaffCredential Credential(Guid accountId, string login, DateTimeOffset now, bool revoked = false) => new()
    {
        StaffCredentialId = Guid.NewGuid(), AccountId = accountId, LoginIdentifierKey = login,
        CredentialState = revoked ? "Revoked" : "Active", RevokedAt = revoked ? now : null,
        PasswordVerifier = revoked ? null : "synthetic-verifier-that-matches-no-password",
        FactorVersion = 1, ChangedAt = now,
    };

    private static async Task AssertReadAuditAsync(
        string connection, Guid actor, string action, string resourceKind, Guid resourceId, int count)
    {
        await using AudDbContext audit = AudDbContext.Create(connection);
        AuditEnvelope[] observations = await audit.AuditEnvelopes.IgnoreQueryFilters()
            .Where(x => x.ActionCode == action && x.ActorAccountId == actor).ToArrayAsync(Cancel);
        Assert.Equal(count, observations.Length);
        Assert.Equal(count, observations.Select(x => x.CorrelationId).Distinct().Count());
        Assert.All(observations, x =>
        {
            Assert.Equal("B", x.EvidenceClass);
            Assert.Equal("SensitiveAccess", x.AuditKind);
            Assert.Equal(resourceKind, x.ResourceKind);
            Assert.Equal(resourceId, x.ResourceId);
            Assert.Null(x.OwnerTenantId);
            Assert.Null(x.ActingOrganizationId);
            Assert.False(string.IsNullOrWhiteSpace(x.CorrelationId));
        });
    }
}
