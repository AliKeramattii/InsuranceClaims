using System.Net;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static InsuranceClaims.Integration.Tests.TenantApiGateTests;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// Which policy each endpoint has, that an endpoint without one is found and refused, and the rules
/// that turn roles and permissions into rights. No database server is needed.
/// </summary>
public sealed class AuthorizationPolicyTests
{
    private const string Anonymous = "anonymous";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>
    /// Adding, removing or opening up an endpoint fails this test until the list is changed on purpose.
    /// </summary>
    [Fact]
    public async Task EveryEndpoint_HasExactlyItsExpectedPolicy()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();

        string[] actual = [.. Endpoints(host)
            .Select(endpoint => $"{Describe(endpoint)} -> {PolicyOf(endpoint) ?? "NONE"}")
            .Order(StringComparer.Ordinal)];

        string[] expected =
        [
            $"GET /api/auth/antiforgery -> {Anonymous}",
            $"GET /api/auth/session -> {AccessPolicies.SignedIn}",
            $"GET /api/platform/catalogs/{{organizationId:guid}}/{{catalog}}/ -> {PlatformOrganizationAccess.Policy}",
            $"PUT /api/platform/catalogs/{{organizationId:guid}}/{{catalog}}/ -> {PlatformOrganizationAccess.Policy}",
            "GET /api/organization/catalogs/{catalog}/ -> Catalog.Select",
            "PUT /api/organization/catalogs/{catalog}/ -> Catalog.Select",
            "GET /api/assignments/{assignmentId:guid}/document-requests/ -> Assignment.Work",
            "POST /api/assignments/{assignmentId:guid}/document-requests/ -> Assignment.Work",
            "POST /api/assessment-offers/{offerId:guid}/decline -> AssessmentOffer.Respond",
            $"GET /api/platform/providers -> {PlatformOrganizationAccess.Policy}",
            $"GET /api/platform/feature-flags/{{organizationId:guid}}/ -> {PlatformOrganizationAccess.Policy}",
            $"GET /api/platform/feature-flags/{{organizationId:guid}}/{{feature}} -> {PlatformOrganizationAccess.Policy}",
            $"GET /api/platform/feature-flags/{{organizationId:guid}}/{{feature}}/history -> {PlatformOrganizationAccess.Policy}",
            $"PUT /api/platform/feature-flags/{{organizationId:guid}}/{{feature}} -> {PlatformOrganizationAccess.Policy}",
            $"GET /api/notifications/ -> {AccessPolicies.SignedIn}",
            $"GET /api/notifications/unread-count -> {AccessPolicies.SignedIn}",
            $"POST /api/notifications/{{notificationId:guid}}/read -> {AccessPolicies.SignedIn}",
            $"POST /api/personal/registrations -> {AccessPolicies.Personal}",
            "GET /api/insurer/intakes/destinations -> Intake.Submit",
            "GET /api/insurer/intakes/ -> Intake.Submit",
            "POST /api/insurer/intakes/ -> Intake.Submit",
            $"POST /api/personal/representations/ -> {AccessPolicies.Personal}",
            $"GET /api/personal/representations/{{requestId:guid}} -> {AccessPolicies.Personal}",
            "POST /api/cases/{caseId:guid}/parties/{partyId:guid}/representations/{requestId:guid} -> Case.PersonalGrant.Manage",
            "GET /api/cases/registration-options -> Case.Read",
            "GET /api/insurer/intakes/options -> Intake.Submit",
            $"GET /api/personal/registrations/options -> {AccessPolicies.Personal}",
            "GET /api/intakes/ -> Intake.Decide",
            "GET /api/intakes/summary -> Intake.Decide",
            "POST /api/intakes/{intakeId:guid}/decision -> Intake.Decide",
            $"GET /api/personal/notifications/ -> {AccessPolicies.Personal}",
            $"GET /api/personal/notifications/unread-count -> {AccessPolicies.Personal}",
            $"POST /api/personal/notifications/{{notificationId:guid}}/read -> {AccessPolicies.Personal}",
            "GET /api/cases/ -> Case.Read",
            "POST /api/cases/ -> Case.CreateDraft",
            "GET /api/cases/{caseId:guid} -> Case.Read",
            "GET /api/cases/{caseId:guid}/history -> Case.Read",
            "GET /api/cases/summary -> Case.Read",
            "POST /api/cases/{caseId:guid}/review/confirm -> Case.ConfirmReview",
            "POST /api/cases/{caseId:guid}/duplicate -> Case.ResolveDuplicate",
            "GET /api/cases/{caseId:guid}/document-requests/ -> DocumentRequest.Read",
            "POST /api/cases/{caseId:guid}/document-requests/ -> DocumentRequest.Manage",
            "GET /api/cases/{caseId:guid}/document-requests/{requestId:guid} -> DocumentRequest.Read",
            "POST /api/cases/{caseId:guid}/document-requests/{requestId:guid}/cancel -> DocumentRequest.Manage",
            "GET /api/cases/{caseId:guid}/document-requests/{requestId:guid}/items/{itemId:guid}/reviews -> DocumentRequest.Read",
            "POST /api/cases/{caseId:guid}/document-requests/{requestId:guid}/items/{itemId:guid}/reviews -> DocumentRequest.Read+DocumentRequest.Review",
            "GET /api/cases/{caseId:guid}/review -> Case.Read",
            "GET /api/cases/{caseId:guid}/duplicate-candidates -> Case.Read",
            "GET /api/cases/{caseId:guid}/parties -> Case.Read",
            "PUT /api/cases/{caseId:guid}/parties -> Case.UpdateDetails",
            "POST /api/cases/{caseId:guid}/parties/{partyId:guid}/personal-grants -> Case.PersonalGrant.Manage",
            "POST /api/cases/{caseId:guid}/parties/{partyId:guid}/personal-grants/revoke -> Case.PersonalGrant.Manage",
            "GET /api/personal/cases/ -> personal-session",
            "GET /api/personal/cases/{caseId:guid} -> personal-session",
            "GET /api/personal/cases/{caseId:guid}/document-requests/ -> personal-session",
            "GET /api/personal/cases/{caseId:guid}/document-requests/{requestId:guid} -> personal-session",
            "POST /api/personal/cases/{caseId:guid}/document-requests/{requestId:guid}/items/{itemId:guid}/responses -> personal-session",
            "GET /api/cases/{caseId:guid}/insurance-policies -> Case.Read",
            "PUT /api/cases/{caseId:guid}/insurance-policies -> Case.UpdateDetails",
            "GET /api/cases/{caseId:guid}/attachments/ -> Case.Read",
            "GET /api/cases/{caseId:guid}/attachments/{attachmentId:guid}/content -> Case.Read",
            "POST /api/cases/{caseId:guid}/attachments/ -> Case.UpdateDraft",
            $"GET /api/setup/status -> {Anonymous}",
            $"GET /health/live -> {Anonymous}",
            $"GET /health/ready -> {Anonymous}",
            "GET /api/members/ -> Member.Read",
            "GET /api/members/{membershipId:guid} -> Member.Read",
            "POST /api/members/ -> Member.Manage+Role.Assign",
            "POST /api/members/accounts -> Member.Manage+Role.Assign",
            "POST /api/members/{membershipId:guid}/password-reset -> Member.Manage",
            "PUT /api/members/{membershipId:guid}/roles -> Role.Assign",
            "POST /api/members/{membershipId:guid}/deactivate -> Member.Manage",
            "GET /api/insurer/members/ -> Member.Read",
            "GET /api/insurer/members/{membershipId:guid} -> Member.Read",
            "POST /api/insurer/members/ -> Member.Manage+Role.Assign",
            "POST /api/insurer/members/accounts -> Member.Manage+Role.Assign",
            "POST /api/insurer/members/{membershipId:guid}/password-reset -> Member.Manage",
            "PUT /api/insurer/members/{membershipId:guid}/roles -> Role.Assign",
            "POST /api/insurer/members/{membershipId:guid}/deactivate -> Member.Manage",
            $"POST /api/auth/sign-out -> {AccessPolicies.SignedIn}",
            $"POST /api/auth/sign-out-all -> {AccessPolicies.SignedIn}",
            $"POST /api/auth/fresh-action -> {AccessPolicies.SignedIn}",
            $"POST /api/auth/personal/otp -> {Anonymous}",
            $"POST /api/auth/personal/sign-in -> {Anonymous}",
            $"POST /api/auth/staff/captcha -> {Anonymous}",
            $"POST /api/auth/staff/otp -> {Anonymous}",
            $"POST /api/auth/staff/resend -> {Anonymous}",
            $"POST /api/auth/staff/password -> {Anonymous}",
            $"POST /api/auth/staff/sign-in -> {Anonymous}",
            "POST /api/cases/{caseId:guid}/register -> Case.UpdateDraft",
            "POST /api/cases/{caseId:guid}/reopen -> Case.Reopen",
            "POST /api/cases/{caseId:guid}/close -> Case.Close",
            "GET /api/cases/{caseId:guid}/closure-history -> Case.Read+ClaimFinance.Read",
            "GET /api/cases/{caseId:guid}/closure-readiness -> Case.Read+ClaimFinance.Read",
            "GET /api/claims/payment-discrepancies -> Case.Read+ClaimFinance.Read",
            "GET /api/organization/relationships -> Relationship.Read",
            "GET /api/organization/domains/ -> TenantDomain.Read",
            "GET /api/organization/domains/{domainId:guid} -> TenantDomain.Read",
            "POST /api/organization/domains/{domainId:guid}/deactivate -> TenantDomain.Manage",
            "POST /api/organization/relationships/{relationshipId:guid}/approve -> Relationship.Approve",
            "GET /api/insurer/organization-relationships -> Relationship.Read",
            "POST /api/insurer/organization-relationships/{relationshipId:guid}/approve -> Relationship.Approve",
            "PUT /api/cases/{caseId:guid}/accident-facts -> Case.UpdateDraft",
            "POST /api/cases/{caseId:guid}/location/search -> Case.UpdateDraft",
            "POST /api/cases/{caseId:guid}/location/map -> Case.UpdateDraft",
            "POST /api/cases/{caseId:guid}/location/reverse -> Case.UpdateDraft",
            "PUT /api/cases/{caseId:guid}/registration-facts -> Case.CorrectRegistration",
            "GET /api/cases/{caseId:guid}/bodily-assessment/Broker -> Assessment.Read",
            "GET /api/cases/{caseId:guid}/bodily-assessment/Offer -> AssessmentOffer.Respond",
            "GET /api/cases/{caseId:guid}/bodily-assessment/Assignment -> Assignment.Work",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Offer -> AssessmentOffer.Manage",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Assign -> Assignment.Reassess",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Terminate -> Assessment.Resolve",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Decline -> AssessmentOffer.Respond",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Reassess -> AssessmentOffer.Reassess",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Withdraw -> AssessmentOffer.Manage",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Accept -> AssessmentOffer.Respond",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Revoke -> Assignment.Revoke",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Start -> Assignment.Work",
            "POST /api/cases/{caseId:guid}/bodily-assessment/RequestDocuments -> Assignment.Work",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Resume -> Assignment.Work",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Submit -> Assignment.Work",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Correct -> Report.Review",
            "POST /api/cases/{caseId:guid}/bodily-assessment/Approve -> Report.Review",
            "POST /api/cases/{caseId:guid}/assessment-offers -> AssessmentOffer.Manage",
            "POST /api/cases/{caseId:guid}/financial-reassessment-offers -> AssessmentOffer.Reassess",
            "POST /api/cases/{caseId:guid}/financial-reassessment-assignments -> Assignment.Reassess",
            "GET /api/cases/{caseId:guid}/claims/ -> ClaimDraft.Read",
            "POST /api/cases/{caseId:guid}/claims/ -> ClaimDraft.Manage",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid} -> ClaimDraft.Read",
            "PUT /api/cases/{caseId:guid}/claims/{requestId:guid} -> ClaimDraft.Manage",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/history -> ClaimDraft.Read",
            "GET /api/cases/{caseId:guid}/claims/financial-summary -> ClaimFinance.Read",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/financial-summary -> ClaimFinance.Read",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/approved-amount/history -> ClaimFinance.Read",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/disposition -> ClaimFinance.Read",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/disposition -> ClaimFinance.Read+ClaimDisposition.Record",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/payments -> ClaimFinance.Read",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/payments/unverified -> ClaimFinance.Read+ClaimFinance.ReportExternalPayment",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/payments/verified -> ClaimFinance.Read+ClaimFinance.RecordVerifiedPayment",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/payments/{paymentId:guid}/history -> ClaimFinance.Read",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/payments/{paymentId:guid}/correction -> ClaimFinance.Read+ClaimFinance.CorrectExternalPayment",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/payments/{paymentId:guid}/void -> ClaimFinance.Read+ClaimFinance.VoidExternalPayment",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/payments/{paymentId:guid}/discrepancies -> ClaimFinance.Read+PaymentDiscrepancy.Report",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/payments/{paymentId:guid}/discrepancies/{discrepancyId:guid}/investigation -> ClaimFinance.Read+PaymentDiscrepancy.Report",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/payments/{paymentId:guid}/discrepancies -> ClaimFinance.Read",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/payments/{paymentId:guid}/discrepancies/{discrepancyId:guid}/resolution -> ClaimFinance.Read+PaymentDiscrepancy.ResolveWithoutAdjustment",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/cancel -> ClaimDraft.Cancel",
            "GET /api/insurer/claim-referrals/ -> ClaimReferral.Read",
            "GET /api/insurer/claim-referrals/{referralId:guid} -> ClaimReferral.Read",
            "POST /api/insurer/claim-referrals/{referralId:guid}/review -> ClaimReferral.Read+ClaimReferral.StartReview",
            "POST /api/insurer/claim-referrals/{referralId:guid}/response -> ClaimReferral.Read+ClaimReferral.Respond",
            "POST /api/insurer/claim-referrals/{referralId:guid}/approved-amount -> ClaimReferral.Read+ClaimFinance.ApproveInitialAmount",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/submit -> ClaimReferral.Submit",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/revise -> ClaimReferral.Revise",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/replacement -> ClaimDraft.Read+ClaimReplacement.Create",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/responses/{version:int} -> ClaimDraft.Read",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/responses/{version:int}/objections -> ClaimDraft.Read",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/responses/{version:int}/objections -> ClaimDraft.Read+ClaimObjection.Register",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/responses/{version:int}/objections/{objectionId:guid}/reviews -> ClaimDraft.Read",
            "POST /api/cases/{caseId:guid}/claims/{requestId:guid}/responses/{version:int}/objections/{objectionId:guid}/reviews -> ClaimDraft.Read+ClaimObjection.Review",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/referral-destination -> ClaimDraft.Read",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/submission-readiness -> ClaimDraft.Read",
            "GET /api/cases/{caseId:guid}/claims/{requestId:guid}/items -> ClaimDraft.Read",
            "PUT /api/cases/{caseId:guid}/claims/{requestId:guid}/items -> ClaimDraft.Manage",
            "PUT /api/cases/{caseId:guid}/claims/{requestId:guid}/referral-destination -> ClaimDraft.Manage",
            "PUT /api/cases/{caseId:guid}/claims/{requestId:guid}/policy-slot -> ClaimDraft.Manage",
            "GET /api/platform/organizations/ -> platform-organization-administration",
            "GET /api/platform/accounts/ -> platform-organization-administration",
            "GET /api/platform/accounts/{accountId}/memberships -> platform-organization-administration",
            "GET /api/platform/role-grants/ -> platform-organization-administration",
            "GET /api/platform/role-grants/{grantId} -> platform-organization-administration",
            "GET /api/platform/organization-relationships/ -> platform-organization-administration",
            "GET /api/platform/organization-relationships/{relationshipId}/history -> platform-organization-administration",
            "GET /api/reports/cases -> Case.Read",
            "GET /api/reports/assessments -> Assessment.Read",
            "GET /api/reports/referrals -> ClaimDraft.Read",
            "GET /api/reports/payments -> ClaimFinance.Read",
            "GET /api/platform/reports/cases -> platform-organization-administration",
            "GET /api/platform/reports/assessments -> platform-organization-administration",
            "GET /api/platform/reports/referrals -> platform-organization-administration",
            "GET /api/platform/reports/payments -> platform-organization-administration",
            "GET /api/assessor/reports/assessments -> Assignment.Work",
            "GET /api/insurer/reports/referrals -> ClaimReferral.Read",
            "GET /api/platform/organizations/{organizationId:guid} -> platform-organization-administration",
            "POST /api/platform/organizations/{organizationId:guid} -> platform-organization-administration",
            "PUT /api/platform/organizations/{organizationId:guid} -> platform-organization-administration",
            "POST /api/platform/organizations/{organizationId:guid}/initial-admin -> platform-organization-administration",
            "GET /api/platform/organizations/{organizationId}/memberships -> platform-organization-administration",
            "GET /api/platform/organizations/{organizationId}/memberships/{membershipId}/role-grants -> platform-organization-administration",
            "GET /api/platform/organizations/{organizationId}/roles/{roleId}/permissions -> platform-organization-administration",
            "POST /api/platform/organizations/{organizationId:guid}/suspend -> platform-organization-administration",
            "POST /api/platform/organizations/{organizationId:guid}/reactivate -> platform-organization-administration",
            "GET /api/platform/organizations/{organizationId}/access-history -> platform-organization-administration",
            "GET /api/platform/organizations/{organizationId:guid}/subscription -> platform-organization-administration",
            "POST /api/platform/organizations/{organizationId:guid}/subscription -> platform-organization-administration",
            "GET /api/platform/organizations/{organizationId:guid}/brand/ -> platform-organization-administration",
            "GET /api/platform/organizations/{organizationId:guid}/brand/history -> platform-organization-administration",
            "PUT /api/platform/organizations/{organizationId:guid}/brand/draft -> platform-organization-administration",
            "POST /api/platform/organizations/{organizationId:guid}/brand/preview -> platform-organization-administration",
            "POST /api/platform/organizations/{organizationId:guid}/brand/publish -> platform-organization-administration",
            "POST /api/platform/organizations/{organizationId:guid}/brand/rollback/{version:int} -> platform-organization-administration",
            "POST /api/platform/organizations/{organizationId:guid}/brand/reset -> platform-organization-administration",
            "GET /api/organization/delegations/ -> brokerage-delegation",
            "GET /api/organization/delegations/{delegationId:guid} -> brokerage-delegation",
            "POST /api/organization/delegations/{delegationId:guid} -> brokerage-delegation",
            "POST /api/organization/delegations/{delegationId:guid}/revoke -> brokerage-delegation",
            "GET /api/insurer/organization-delegations/ -> insurer-delegation",
            "GET /api/insurer/organization-delegations/{delegationId:guid} -> insurer-delegation",
            "POST /api/insurer/organization-delegations/{delegationId:guid} -> insurer-delegation",
            "POST /api/insurer/organization-delegations/{delegationId:guid}/revoke -> insurer-delegation",
            "GET /api/platform/organizations/{organizationId:guid}/delegations/ -> platform-organization-administration",
            "GET /api/platform/organizations/{organizationId:guid}/delegations/{delegationId:guid} -> platform-organization-administration",
            "POST /api/platform/organizations/{organizationId:guid}/delegations/{delegationId:guid} -> platform-organization-administration",
            "POST /api/platform/organizations/{organizationId:guid}/delegations/{delegationId:guid}/revoke -> platform-organization-administration",
            "GET /api/brand/ -> Brand.Read",
            "GET /api/brand/history -> Brand.Read",
            "PUT /api/brand/draft -> Brand.Manage",
            "POST /api/brand/preview -> Brand.Manage",
            "POST /api/brand/publish -> Brand.Publish",
            "POST /api/brand/rollback/{version:int} -> Brand.Publish",
            "POST /api/brand/reset -> Brand.Publish",
            "GET /api/cases/{caseId:guid}/assessment -> Assessment.Read",
            "GET /api/cases/{caseId:guid}/assessment/status -> Assessment.Read",
            "GET /api/cases/{caseId:guid}/assessment/assignments/{assignmentId:guid}/progress-history -> Assessment.Read",
            "POST /api/cases/{caseId:guid}/assessment-rounds/{offerId:guid}/resolve -> Assessment.Resolve",
            "GET /api/assessment-offers/mine -> AssessmentOffer.Respond",
            "POST /api/assessment-offers/{offerId:guid}/accept -> AssessmentOffer.Respond",
            "POST /api/assessment-offers/{offerId:guid}/revoke -> AssessmentOffer.Manage",
            "GET /api/assignments/mine -> Assignment.Work",
            "PUT /api/assignments/{assignmentId:guid}/progress -> Assignment.Work",
            "POST /api/assignments/{assignmentId:guid}/revoke -> Assignment.Revoke",
            "GET /api/assignments/{assignmentId:guid}/report/ -> Assignment.Work",
            "PUT /api/assignments/{assignmentId:guid}/report/ -> Assignment.Work",
            "POST /api/assignments/{assignmentId:guid}/report/submit -> Assignment.Work",
            "POST /api/assignments/{assignmentId:guid}/report/versions/{v:int}/approve -> Report.Review",
            "POST /api/assignments/{assignmentId:guid}/report/request-correction -> Report.Review",
            "GET /api/assignments/{assignmentId:guid}/attachments/ -> Assignment.Work",
            "POST /api/assignments/{assignmentId:guid}/attachments/ -> Assignment.Work",
            "GET /api/assignments/{assignmentId:guid}/attachments/{attachmentId:guid}/content -> Assignment.Work",
        ];
        Assert.Equal(expected.Order(StringComparer.Ordinal), actual);
    }

    /// <summary>A bare RequireAuthorization() names no policy and counts as none.</summary>
    [Fact]
    public async Task AnEndpointWithoutAPolicy_IsDetected()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            ExtraEndpoints = app =>
            {
                app.MapGet("/api/synthetic/forgotten", () => "synthetic");
                app.MapGet("/api/synthetic/unnamed", () => "synthetic").RequireAuthorization();
            },
        });

        string[] unprotected = [.. Endpoints(host)
            .Where(endpoint => PolicyOf(endpoint) is null)
            .Select(Describe)
            .Order(StringComparer.Ordinal)];

        Assert.Equal(["GET /api/synthetic/forgotten", "GET /api/synthetic/unnamed"], unprotected);
    }

    [Fact]
    public async Task AnEndpointWithoutAPolicy_IsRefusedToEveryone()
    {
        bool reached = false;
        await using ApiTestHost host = await ApiTestHost.StartAsync(new ApiTestHost.Settings(ConnectionString: null)
        {
            AllowTestSignIn = true,
            ExtraEndpoints = app => app.MapGet("/api/synthetic/forgotten", () =>
            {
                reached = true;
                return "synthetic";
            }),
        });
        using HttpClient anonymous = host.Anonymous();
        using HttpClient signedIn = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());

        using HttpResponseMessage unknown = await anonymous.GetAsync("/api/synthetic/forgotten", Cancel);
        using HttpResponseMessage known = await signedIn.GetAsync("/api/synthetic/forgotten", Cancel);

        await AssertProblemAsync(unknown, HttpStatusCode.Unauthorized, "authentication_required");
        await AssertProblemAsync(known, HttpStatusCode.Forbidden, "access_denied");
        Assert.False(reached);
    }

    [Theory]
    [InlineData("/api/organization/domains")]
    [InlineData("/api/organization/domains/11111111-1111-1111-1111-111111111111/activate")]
    public async Task DomainDeploymentPostsAreDeniedEvenWithAValidCsrfToken(string path)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient signedIn = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), Guid.NewGuid());
        using HttpResponseMessage validCsrf = await signedIn.PostAsync(path, null, Cancel);
        await AssertProblemAsync(validCsrf, HttpStatusCode.Forbidden, "access_denied");

        signedIn.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        using HttpResponseMessage noCsrf = await signedIn.PostAsync(path, null, Cancel);
        await AssertProblemAsync(noCsrf, HttpStatusCode.BadRequest, "antiforgery_rejected");
    }

    [Theory]
    [InlineData(RoleTypes.Broker, true)]
    [InlineData(RoleTypes.Operator, true)]
    [InlineData(RoleTypes.Assessor, false)]
    [InlineData(RoleTypes.BrokerageAdmin, false)]
    [InlineData(RoleTypes.InsuranceCompanyAdmin, false)]
    [InlineData(RoleTypes.InsuranceClaimsOperator, false)]
    [InlineData("SyntheticRole", false)]
    [InlineData("broker", false)]
    public void OnlyBrokersAndOperators_MayHoldCaseOperations(string roleType, bool allowed)
    {
        MembershipAuthority authority = new(
            [roleType],
            [
                Held(roleType, TenantOperations.ReadCase),
                Held(roleType, TenantOperations.CreateDraftCase),
                Held(roleType, TenantOperations.UpdateDraftCase),
            ]);

        Assert.Equal(allowed, authority.Allows(TenantOperations.ReadCase));
        Assert.Equal(allowed, authority.Allows(TenantOperations.CreateDraftCase));
        Assert.Equal(allowed, authority.Allows(TenantOperations.UpdateDraftCase));
    }

    [Theory]
    [InlineData(RoleTypes.BrokerageAdmin, true)]
    [InlineData(RoleTypes.Broker, false)]
    [InlineData(RoleTypes.Operator, false)]
    [InlineData(RoleTypes.Assessor, false)]
    [InlineData(RoleTypes.InsuranceCompanyAdmin, false)]
    public void OnlyABrokerageAdministrator_MayHoldMemberOperations_AndTheyNeedMfa(string roleType, bool allowed)
    {
        TenantOperation[] operations =
            [TenantOperations.ReadMembers, TenantOperations.ManageMembers, TenantOperations.AssignRoles];
        MembershipAuthority authority = new([roleType], [.. operations.Select(x => Held(roleType, x))]);

        Assert.All(operations, operation => Assert.Equal(allowed, authority.Allows(operation)));
        Assert.True(authority.RequiresMfa);
    }

    [Fact]
    public void ARoleAlone_OrAPermissionForSomethingElse_AllowsNothing()
    {
        MembershipAuthority roleOnly = new([RoleTypes.Broker], []);
        MembershipAuthority readOnly = new([RoleTypes.Broker], [Held(RoleTypes.Broker, TenantOperations.ReadCase)]);
        MembershipAuthority otherKind = new(
            [RoleTypes.Broker],
            [new HeldPermission(RoleTypes.Broker, TenantOperations.ReadCase.Code, "Document")]);

        Assert.False(roleOnly.Allows(TenantOperations.ReadCase));
        Assert.False(readOnly.Allows(TenantOperations.UpdateDraftCase));
        Assert.False(readOnly.Allows(TenantOperations.CreateDraftCase));
        Assert.False(otherKind.Allows(TenantOperations.ReadCase));
    }

    [Theory]
    [InlineData(RoleTypes.Broker, false)]
    [InlineData(RoleTypes.Operator, false)]
    [InlineData(RoleTypes.Assessor, false)]
    [InlineData(RoleTypes.InsuranceClaimsOperator, false)]
    [InlineData(RoleTypes.BrokerageAdmin, true)]
    [InlineData(RoleTypes.InsuranceCompanyAdmin, true)]
    [InlineData("SyntheticRole", true)]
    public void Mfa_IsRequiredForAdministratorsAndUnknownRoles(string roleType, bool required)
    {
        Assert.Equal(required, new MembershipAuthority([roleType], []).RequiresMfa);
        // One such role is enough, whatever else the member also is.
        Assert.Equal(required, new MembershipAuthority([RoleTypes.Broker, roleType], []).RequiresMfa);
    }

    [Fact]
    public void Mfa_IsRequiredForAnyOperationNotKnownToBeHarmless_AndForAMemberWithoutRoles()
    {
        HeldPermission payment = new(RoleTypes.Broker, "Synthetic.RecordPayment", "Case");
        MembershipAuthority ordinary = new(
            [RoleTypes.Broker],
            [
                Held(RoleTypes.Broker, TenantOperations.ReadCase),
                Held(RoleTypes.Broker, TenantOperations.CreateDraftCase),
                Held(RoleTypes.Broker, TenantOperations.UpdateDraftCase),
            ]);

        Assert.False(ordinary.RequiresMfa);
        Assert.True(new MembershipAuthority([RoleTypes.Broker], [.. ordinary.Permissions, payment]).RequiresMfa);
        Assert.True(new MembershipAuthority([], []).RequiresMfa);
    }

    [Theory]
    [InlineData(RoleTypes.Broker, true)]
    [InlineData(RoleTypes.Operator, true)]
    [InlineData(RoleTypes.Assessor, false)]
    [InlineData(RoleTypes.BrokerageAdmin, false)]
    public void CaseDetails_AreForBrokerAndOperator_WithoutASecondFactor(string roleType, bool allowed)
    {
        MembershipAuthority authority = new([roleType], [Held(roleType, TenantOperations.UpdateCaseDetails)]);

        Assert.Equal(allowed, authority.Allows(TenantOperations.UpdateCaseDetails));
        Assert.Equal(roleType == RoleTypes.BrokerageAdmin, authority.RequiresMfa);
    }

    [Theory]
    [InlineData(RoleTypes.Broker, true, true, false)]
    [InlineData(RoleTypes.Operator, true, false, false)]
    [InlineData(RoleTypes.Assessor, false, false, true)]
    [InlineData(RoleTypes.BrokerageAdmin, false, false, false)]
    public void StaffOfferAssessments_BrokersReview_AssessorsDoTheWork_WithoutASecondFactor(
        string roleType, bool offers, bool reviews, bool works)
    {
        TenantOperation[] operations =
        [
            TenantOperations.ManageAssessmentOffers, TenantOperations.ReadAssessment,
            TenantOperations.RevokeAssignments, TenantOperations.ReviewReports,
            TenantOperations.RespondToAssessmentOffers, TenantOperations.WorkOnAssignments,
        ];
        MembershipAuthority authority = new([roleType], [.. operations.Select(x => Held(roleType, x))]);

        Assert.Equal(offers, authority.Allows(TenantOperations.ManageAssessmentOffers));
        Assert.Equal(offers, authority.Allows(TenantOperations.ReadAssessment));
        Assert.Equal(reviews, authority.Allows(TenantOperations.RevokeAssignments));
        Assert.Equal(reviews, authority.Allows(TenantOperations.ReviewReports));
        Assert.Equal(works, authority.Allows(TenantOperations.RespondToAssessmentOffers));
        Assert.Equal(works, authority.Allows(TenantOperations.WorkOnAssignments));
        Assert.Equal(roleType == RoleTypes.BrokerageAdmin, authority.RequiresMfa);
    }

    [Theory]
    [InlineData(RoleTypes.Broker, false, true, true)]
    [InlineData(RoleTypes.Operator, true, false, true)]
    [InlineData(RoleTypes.Assessor, false, false, false)]
    [InlineData(RoleTypes.BrokerageAdmin, false, false, false)]
    public void ReviewIsTheOperators_DuplicatesAreTheBrokers_AndNeitherNeedsASecondFactor(
        string roleType, bool confirms, bool resolves, bool requests)
    {
        TenantOperation[] operations =
        [
            TenantOperations.ConfirmCaseReview, TenantOperations.ResolveDuplicateCase,
            TenantOperations.ReadDocumentRequests, TenantOperations.ManageDocumentRequests,
        ];
        MembershipAuthority authority = new([roleType], [.. operations.Select(x => Held(roleType, x))]);

        Assert.Equal(confirms, authority.Allows(TenantOperations.ConfirmCaseReview));
        Assert.Equal(resolves, authority.Allows(TenantOperations.ResolveDuplicateCase));
        Assert.Equal(requests, authority.Allows(TenantOperations.ReadDocumentRequests));
        Assert.Equal(requests, authority.Allows(TenantOperations.ManageDocumentRequests));
        Assert.Equal(roleType == RoleTypes.BrokerageAdmin, authority.RequiresMfa);
    }

    private static HeldPermission Held(string roleType, TenantOperation operation) =>
        new(roleType, operation.Code, operation.ResourceKind);

    /// <summary>Nobody has proved anything yet where these are called, so only the client's allowance bounds them.</summary>
    [Fact]
    public async Task EveryAnonymousChange_IsRateLimited()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();

        string[] limits = [.. Endpoints(host)
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null && !Describe(endpoint).StartsWith("GET ", StringComparison.Ordinal))
            .Select(endpoint => $"{Describe(endpoint)} -> {endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName ?? "NONE"}")
            .Order(StringComparer.Ordinal)];

        Assert.Equal(
        [
            "POST /api/auth/personal/otp -> authentication",
            "POST /api/auth/personal/sign-in -> authentication",
            "POST /api/auth/staff/captcha -> captcha",
            "POST /api/auth/staff/otp -> authentication",
            "POST /api/auth/staff/password -> authentication",
            "POST /api/auth/staff/resend -> authentication",
            "POST /api/auth/staff/sign-in -> authentication",
        ], limits);
    }

    private static IEnumerable<RouteEndpoint> Endpoints(ApiTestHost host) =>
        host.Services.GetRequiredService<EndpointDataSource>().Endpoints.Cast<RouteEndpoint>();

    private static string Describe(RouteEndpoint endpoint) =>
        $"{string.Join(',', endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["ANY"])} {endpoint.RoutePattern.RawText}";

    /// <summary>
    /// The single policy an endpoint states, or null if it states none or several. Several tenant
    /// operations are one policy, since a caller needs every one of them.
    /// </summary>
    private static string? PolicyOf(Endpoint endpoint)
    {
        List<string> stated = [.. endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>()
            .SelectMany(policy => policy.Requirements.OfType<TenantPermissionRequirement>())
            .Select(requirement => requirement.Operation.Code)];
        stated.AddRange(endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>()
            .SelectMany(policy => policy.Requirements.OfType<InsurerPermissionRequirement>())
            .Select(requirement => requirement.Operation.Code));
        if (stated.Count > 1)
        {
            stated = [string.Join('+', stated)];
        }

        if (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            stated.Add(Anonymous);
        }

        stated.AddRange(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Where(data => !string.IsNullOrWhiteSpace(data.Policy))
            .Select(data => data.Policy!));

        return stated.Count == 1 ? stated[0] : null;
    }
}
