using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using InsuranceClaims.Modules.Iam.Authentication;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.AspNetCore.Http;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

public sealed class PlatformOrganizationPolicyTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AnOrganizationSessionCannotReadOrCreatePlatformOrganizations()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient anonymous = host.Anonymous();
        using HttpClient member = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        string target = $"{PlatformOrganizationAccess.Route}/{Guid.NewGuid()}";

        using HttpResponseMessage challenge = await anonymous.GetAsync(target, Cancel);
        await AssertProblemAsync(challenge, HttpStatusCode.Unauthorized, "authentication_required");
        using HttpResponseMessage denied = await member.GetAsync(target + "/brand", Cancel);
        await AssertProblemAsync(denied, HttpStatusCode.Forbidden, "access_denied");
        using HttpResponseMessage create = await member.PostAsJsonAsync(target,
            new { organizationType = "Brokerage", displayName = "Synthetic" }, Cancel);
        await AssertProblemAsync(create, HttpStatusCode.Forbidden, "access_denied");
    }

    [Theory]
    [InlineData(AuthLevels.Mfa, true, false, false, true)]
    [InlineData(AuthLevels.Password, true, false, false, false)]
    [InlineData(AuthLevels.Otp, true, false, false, false)]
    [InlineData(AuthLevels.Mfa, false, false, false, false)]
    [InlineData(AuthLevels.Mfa, true, true, false, false)]
    [InlineData(AuthLevels.Mfa, true, false, true, false)]
    public void PlatformAuthorityRequiresItsOwnMfaContext(string authLevel, bool grant, bool membership,
        bool tenantHost, bool expected)
    {
        DefaultHttpContext http = new();
        if (tenantHost)
        {
            http.Features.Set(new TenantRequestContext(Guid.NewGuid(), Guid.NewGuid(), "Synthetic"));
        }

        List<Claim> claims =
        [
            new(SessionClaimTypes.AuthLevel, authLevel),
            new(SessionClaimTypes.SessionId, Guid.NewGuid().ToString()),
            new(SessionClaimTypes.AccountId, Guid.NewGuid().ToString()),
        ];
        if (grant)
        {
            claims.Add(new(SessionClaimTypes.PlatformGrantId, Guid.NewGuid().ToString()));
        }
        if (membership)
        {
            claims.Add(new(SessionClaimTypes.MembershipId, Guid.NewGuid().ToString()));
        }

        Assert.Equal(expected, PlatformOrganizationAccess.IsAllowed(new ClaimsPrincipal(new ClaimsIdentity(claims, "fixture")), http));
    }

    [Theory]
    [InlineData(PlatformOrganizationAccess.Create, true)]
    [InlineData(PlatformOrganizationAccess.Update, false)]
    [InlineData(PlatformOrganizationAccess.AssignInitialAdmin, false)]
    [InlineData(PlatformOrganizationAccess.BrandPrefix + "SaveDraft", true)]
    [InlineData(PlatformOrganizationAccess.BrandPrefix + "Reset", true)]
    [InlineData(PlatformOrganizationAccess.BrandPrefix + "Publish", false)]
    [InlineData("Case.Close", false)]
    public void OnlyInitialWriteActionsAcceptTheEmptyVersion(string operation, bool expected)
    {
        Assert.Equal(expected, FreshActionMfa.IsVersionTag("\"0\"", operation));
    }
}
