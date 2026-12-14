using System.Net;
using System.Net.Http.Json;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

[Collection(SqlSchemaCollection.Name)]
public sealed class SqlOrganizationDelegationTests(SqlSchemaFixture schema)
{
    private const string EmptyVersion = "\"0\"";
    private const string Delegations = "/api/organization/delegations";
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OnlyAnExplicitCeilingAllowsDelegationAndItsRevocationTakesEffectInAnExistingSession()
    {
        string connection = schema.RequireConnectionString();
        TwoTenants tenants = await TwoTenants.SeedAsync(connection);
        Broker scope = tenants.A.Broker;
        await using ApiTestHost host = await ApiTestHost.StartAsync(connection);
        (_, _, HttpClient platformClient) = await SqlPlatformOrganizationTests.PlatformSignInAsync(host, connection);
        using var platform = platformClient;
        Broker issuer = await AdministratorAsync(host, connection, tenants, scope, TenantOperations.ReadBranding);
        Broker recipient = await AdministratorAsync(host, connection, tenants, scope);
        using HttpClient grantor = await host.SignedInAsync(issuer.AccountId, issuer.MembershipId, issuer.OrganizationId);
        using HttpClient grantee = await host.SignedInAsync(recipient.AccountId, recipient.MembershipId, recipient.OrganizationId);
        using HttpClient foreign = await host.SignedInAsync(tenants.B.Broker.AccountId,
            tenants.B.Broker.MembershipId, tenants.B.Broker.OrganizationId);

        using var canExecute = await grantor.GetAsync("/api/brand", Cancel);
        Assert.Equal(HttpStatusCode.OK, canExecute.StatusCode);
        using var before = await grantee.GetAsync("/api/brand", Cancel);
        await AssertProblemAsync(before, HttpStatusCode.Forbidden, "permission_denied");

        Guid ceilingId = Guid.NewGuid();
        Guid childId = Guid.NewGuid();
        string code = TenantOperations.ReadBranding.Code;
        string childPath = $"{Delegations}/{childId}";
        DateTimeOffset expiry = host.Clock.GetUtcNow().AddMinutes(20);
        object child = new { membershipId = recipient.MembershipId, operation = code, expiresAt = expiry, sourceDelegationId = ceilingId };

        using var withoutCeiling = await WriteAsync(grantor, childPath, child, EmptyVersion);
        await AssertProblemAsync(withoutCeiling, HttpStatusCode.Forbidden, "delegation_scope_denied");

        string ceilingPath = $"{PlatformOrganizationAccess.Route}/{scope.OrganizationId}/delegations/{ceilingId}";
        object ceiling = new { membershipId = issuer.MembershipId, operation = code, expiresAt = expiry.AddMinutes(5), mayDelegate = true };
        string rootOtp = await FreshAsync(host, platform, DelegationActions.PlatformGrant, ceilingId, EmptyVersion, scope.OrganizationId);
        using var root = await WriteAsync(platform, ceilingPath, ceiling, EmptyVersion, rootOtp);
        Assert.Equal(HttpStatusCode.Created, root.StatusCode);
        string rootVersion = root.Headers.ETag!.ToString();

        using var wrongOrganization = await WriteAsync(foreign, childPath, child, EmptyVersion);
        await AssertProblemAsync(wrongOrganization, HttpStatusCode.Forbidden, "delegation_scope_denied");
        using var cannotWiden = await WriteAsync(grantor, childPath, new
        {
            membershipId = recipient.MembershipId, operation = TenantOperations.PublishBranding.Code,
            expiresAt = expiry, sourceDelegationId = ceilingId,
        }, EmptyVersion);
        await AssertProblemAsync(cannotWiden, HttpStatusCode.Forbidden, "delegation_scope_denied");
        using var cannotExtend = await WriteAsync(grantor, childPath, new
        {
            membershipId = recipient.MembershipId, operation = code, expiresAt = expiry.AddHours(1), sourceDelegationId = ceilingId,
        }, EmptyVersion);
        await AssertProblemAsync(cannotExtend, HttpStatusCode.Forbidden, "delegation_scope_denied");
        using var cannotSelfGrant = await WriteAsync(grantor, childPath, new
        {
            membershipId = issuer.MembershipId, operation = code, expiresAt = expiry, sourceDelegationId = ceilingId,
        }, EmptyVersion);
        await AssertProblemAsync(cannotSelfGrant, HttpStatusCode.Forbidden, "delegation_scope_denied");
        using var noFresh = await WriteAsync(grantor, childPath, child, EmptyVersion);
        await AssertProblemAsync(noFresh, HttpStatusCode.Forbidden, "fresh_mfa_required");

        string childOtp = await FreshAsync(host, grantor, DelegationActions.Grant, childId, EmptyVersion);
        using var issued = await WriteAsync(grantor, childPath, child, EmptyVersion, childOtp);
        Assert.Equal(HttpStatusCode.Created, issued.StatusCode);
        string childVersion = issued.Headers.ETag!.ToString();
        using var granted = await grantee.GetAsync("/api/brand", Cancel);
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        using var visible = await grantee.GetAsync(childPath, Cancel);
        Assert.True((await ReadBodyAsync(visible)).GetProperty("isEffective").GetBoolean());
        using var hidden = await foreign.GetAsync(childPath, Cancel);
        await AssertProblemAsync(hidden, HttpStatusCode.NotFound, "resource_unavailable");
        using var cannotRevokeFromRecipient = await WriteAsync(grantee, childPath + "/revoke", null, childVersion);
        await AssertProblemAsync(cannotRevokeFromRecipient, HttpStatusCode.Forbidden, "delegation_scope_denied");
        using var stale = await WriteAsync(grantor, childPath + "/revoke", null, rootVersion);
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "stale_version");

        string childRevokeOtp = await FreshAsync(host, grantor, DelegationActions.Revoke, childId, childVersion);
        using var ended = await WriteAsync(grantor, childPath + "/revoke", null, childVersion, childRevokeOtp);
        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        using var immediatelyDenied = await grantee.GetAsync("/api/brand", Cancel);
        await AssertProblemAsync(immediatelyDenied, HttpStatusCode.Forbidden, "permission_denied");

        Guid replacementId = Guid.NewGuid();
        string replacementPath = $"{Delegations}/{replacementId}";
        string replacementOtp = await FreshAsync(host, grantor, DelegationActions.Grant, replacementId, EmptyVersion);
        using var replacement = await WriteAsync(grantor, replacementPath, child, EmptyVersion, replacementOtp);
        Assert.Equal(HttpStatusCode.Created, replacement.StatusCode);
        using var activeAgain = await grantee.GetAsync("/api/brand", Cancel);
        Assert.Equal(HttpStatusCode.OK, activeAgain.StatusCode);

        string revokeOtp = await FreshAsync(host, platform, DelegationActions.PlatformRevoke, ceilingId, rootVersion, scope.OrganizationId);
        using var revoked = await WriteAsync(platform, ceilingPath + "/revoke", null, rootVersion, revokeOtp);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        using var after = await grantee.GetAsync("/api/brand", Cancel);
        await AssertProblemAsync(after, HttpStatusCode.Forbidden, "permission_denied");
        using var history = await grantee.GetAsync(replacementPath, Cancel);
        Assert.False((await ReadBodyAsync(history)).GetProperty("isEffective").GetBoolean());

        await using AudDbContext audit = AudDbContext.Create(connection);
        Assert.True(await audit.AuditEnvelopes.IgnoreQueryFilters().AnyAsync(x =>
            x.ActionCode == DelegationActions.Grant && x.ResourceId == childId
            && x.OwnerTenantId == scope.TenantId && x.ActorAccountId == issuer.AccountId, Cancel));
    }

    private static async Task<Broker> AdministratorAsync(ApiTestHost host, string connection, TwoTenants tenants,
        Broker scope, params TenantOperation[] held)
    {
        var staff = await SqlPlatformOrganizationTests.EnrollAsync(host, connection);
        var member = new Broker(staff.AccountId, scope.OrganizationId, scope.TenantId, Guid.NewGuid());
        await using OrgDbContext database = OrgDbContext.Create(connection);
        database.Memberships.Add(new Membership
        {
            MembershipId = member.MembershipId, OrganizationId = member.OrganizationId, AccountId = member.AccountId,
            MembershipState = "Active", EffectiveFrom = host.Clock.GetUtcNow(),
        });
        await database.SaveChangesAsync(Cancel);
        await tenants.GrantRoleAsync(member, RoleTypes.BrokerageAdmin, held);
        return member;
    }

    private static async Task<string> FreshAsync(ApiTestHost host, HttpClient browser, string action, Guid id, string version,
        Guid? organizationId = null)
    {
        using var response = await browser.PostAsJsonAsync("/api/auth/fresh-action",
            new { operation = action, delegationId = id, organizationId, version, captchaResponse = ApiTestHost.SyntheticCaptcha }, Cancel);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return host.Codes.Latest;
    }

    private static async Task<HttpResponseMessage> WriteAsync(HttpClient browser, string path, object? body, string version, string? otp = null)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }
        request.Headers.TryAddWithoutValidation("If-Match", version);
        if (otp is not null)
        {
            request.Headers.Add(FreshActionMfa.CodeHeader, otp);
        }

        return await browser.SendAsync(request, Cancel);
    }
}
