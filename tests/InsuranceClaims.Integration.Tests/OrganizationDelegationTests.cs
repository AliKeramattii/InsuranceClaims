using System.Net;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Api;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Modules.Org.Tenancy;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

public sealed class OrganizationDelegationTests
{
    [Fact]
    public async Task DelegationReadsRequireMfaEvenForSomeoneWithAMembershipClaim()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        const string path = "/api/organization/delegations";
        var cancel = TestContext.Current.CancellationToken;
        using var unauthenticated = await anonymous.GetAsync(path, cancel);
        await AssertProblemAsync(unauthenticated, HttpStatusCode.Unauthorized, "authentication_required");
        using var weak = await member.GetAsync(path, cancel);
        await AssertProblemAsync(weak, HttpStatusCode.Forbidden, "delegation_context_unavailable");
    }

    [Fact]
    public void TheLiveAuthorityAndHistoryQueriesTranslateToSqlServer()
    {
        using OrgDbContext database = OrgDbContext.Create("Server=model-only.invalid;Database=ModelOnly;Integrated Security=True");
        var actor = new DelegationActor(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, false);
        Guid id = Guid.NewGuid();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        string effective = DelegationAuthority.EffectiveBindings(database, now)
            .Where(x => x.MembershipId == actor.MembershipId && !x.MayDelegate)
            .Select(x => new HeldPermission(x.RoleType, x.Operation, x.ResourceKind)).ToQueryString();
        string history = DelegationEndpoints.Visible(database, actor, now)
            .Where(x => x.Detail.DelegationId == id).ToQueryString();
        Assert.Contains("Org_AuthorityDelegation", effective);
        Assert.Contains("Org_Membership", effective);
        Assert.Contains("RevokedAt", effective);
        Assert.Contains("DelegationEligible", effective);
        Assert.Contains("SourceDelegationId", history);
        Assert.Contains("OrganizationId", history);
    }

    [Theory]
    [InlineData("Brand.Publish", false, true)]
    [InlineData("Brand.Publish", true, false)]
    [InlineData("ClaimReferral.StartReview", true, true)]
    [InlineData("ClaimReferral.StartReview", false, false)]
    [InlineData("ClaimFinance.ApproveInitialAmount", true, false)]
    [InlineData("Case.PersonalGrant.Manage", false, false)]
    [InlineData("Role.Assign", false, false)]
    [InlineData("Role.Assign", true, true)]
    [InlineData("Member.Read", true, true)]
    [InlineData("Member.Manage", true, true)]
    [InlineData("PlatformDelegation.Grant", false, false)]
    public void DelegationRequiresAnApprovedOperationForThatOrganizationType(string code, bool insurer, bool allowed) =>
        Assert.Equal(allowed, DelegationPermissions.Find(code, insurer) is not null);

    [Fact]
    public void ExecutionRetainsTheOperationRoleAndResourceRestrictions()
    {
        Assert.True(DelegationPermissions.AllowsExecution(new(RoleTypes.BrokerageAdmin, "Brand.Publish", "Brand")));
        Assert.False(DelegationPermissions.AllowsExecution(new(RoleTypes.Operator, "Brand.Publish", "Brand")));
        Assert.False(DelegationPermissions.AllowsExecution(new(RoleTypes.BrokerageAdmin, "Brand.Publish", "Membership")));
        Assert.True(DelegationPermissions.AllowsExecution(new(RoleTypes.InsuranceCompanyAdmin, "Role.Assign", "RoleGrant")));
        Assert.False(DelegationPermissions.AllowsExecution(new(RoleTypes.InsuranceClaimsOperator, "Role.Assign", "RoleGrant")));
        Assert.False(DelegationPermissions.AllowsExecution(new(RoleTypes.BrokerageAdmin, "Role.Assign", "RoleGrant")));
    }

    [Fact]
    public void PlatformMfaBindsTheDelegationToItsOrganizationAndAction()
    {
        var actor = new FreshActionMfa.FreshActor(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Platform: true);
        var challenge = PendingChallenge.Create(actor.MembershipId, DateTimeOffset.UtcNow);
        Guid organization = Guid.NewGuid();
        Guid delegation = Guid.NewGuid();
        const string zero = "\"0\"";
        byte[] binding = FreshActionMfa.Binding(challenge, actor, DelegationActions.PlatformGrant, delegation, zero, organization);
        Assert.NotEqual(binding, FreshActionMfa.Binding(challenge, actor, DelegationActions.PlatformGrant, delegation, zero, Guid.NewGuid()));
        Assert.NotEqual(binding, FreshActionMfa.Binding(challenge, actor, DelegationActions.PlatformGrant, Guid.NewGuid(), zero, organization));
        Assert.NotEqual(binding, FreshActionMfa.Binding(challenge, actor, DelegationActions.PlatformRevoke, delegation, zero, organization));
        Assert.True(FreshActionMfa.IsVersionTag(zero, DelegationActions.Grant));
        Assert.False(FreshActionMfa.IsVersionTag(zero, DelegationActions.Revoke));
    }
}
