using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Modules.Cfg.Persistence;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Modules.Ntf.Persistence;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;
using static InsuranceClaims.Integration.Tests.SyntheticUnitOfWork;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Fails when the tenant filter or the write check is removed. Needs no database server.</summary>
public sealed class TenantFilterModelTests
{
    // Never opened: SQL is only generated, and a refused save does not reach the server.
    private const string Offline = "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True";

    /// <summary>
    /// The outbox carries an owner but is read only by the dispatcher, across tenants. It must be
    /// given its own scoping before an API reads it.
    /// </summary>
    private static readonly string[] SystemOnly = ["Ops_OutboxEvent"];

    [Fact]
    public void EveryTenantOwnedEntity_HasTheTenantFilter()
    {
        using AsmDbContext asm = AsmDbContext.Create(Offline);
        using AudDbContext aud = AudDbContext.Create(Offline);
        using CaseDbContext cases = CaseDbContext.Create(Offline);
        using CfgDbContext cfg = CfgDbContext.Create(Offline);
        using ClmDbContext claims = ClmDbContext.Create(Offline);
        using DocDbContext doc = DocDbContext.Create(Offline);
        using IamDbContext iam = IamDbContext.Create(Offline);
        using NtfDbContext ntf = NtfDbContext.Create(Offline);
        using OperationsDbContext ops = OperationsDbContext.Create(Offline);
        using OrgDbContext org = OrgDbContext.Create(Offline);

        List<IEntityType> owned = new DbContext[] { asm, aud, cases, cfg, claims, doc, iam, ntf, ops, org }
            .SelectMany(context => context.Model.GetEntityTypes())
            .Where(entity => entity.FindProperty("OwnerTenantId") is not null)
            .Where(entity => !SystemOnly.Contains(entity.GetTableName()))
            .ToList();

        Assert.Equal(
            [
                "Asm_AssessmentOffer", "Asm_Assignment", "Asm_AssignmentProgressChange", "Asm_BodilyEvent", "Asm_OfferDecline", "Asm_ReportAttachment", "Asm_ReportVersion",
                "Aud_AuditEnvelope", "Case_CaseDuplicate", "Case_CaseHistory", "Case_CaseInsurancePolicy", "Case_CaseParty",
                "Case_CasePartyRole", "Case_CaseRecord", "Case_CaseReview",
                "Case_CaseVehicle", "Case_Intake", "Case_IntakeDecision", "Case_PersonalCaseGrant", "Case_Representation", "Cfg_BrandProfile", "Cfg_BrandPublication", "Clm_ClaimAmountDecision", "Clm_ClaimDisposition",
                "Clm_ClaimDraftItem",
                "Clm_ClaimObjection", "Clm_ClaimObjectionReview", "Clm_ClaimPayment", "Clm_ClaimPaymentDiscrepancy",
                "Clm_ClaimPaymentDiscrepancyInvestigation", "Clm_ClaimPaymentDiscrepancyResolution", "Clm_ClaimPaymentVersion", "Clm_ClaimReferral",
                "Clm_ClaimRequest", "Clm_ClaimReviewEvent", "Clm_ClaimVersion", "Clm_RecipientAllocation",
                "Doc_Document", "Doc_DocumentRequest", "Doc_DocumentRequestItem", "Doc_DocumentRequestItemReview",
                "Doc_DocumentRequestSubmission", "Doc_DocumentVersion", "Doc_FileObject", "Ntf_InAppNotification",
                "Ops_TechnicalReceipt",
            ],
            owned.Select(entity => entity.GetTableName()!).Order(StringComparer.Ordinal));
        Assert.All(owned, entity => Assert.True(
            entity.FindDeclaredQueryFilter("Tenant") is not null,
            $"{entity.GetTableName()} has no tenant filter."));
    }

    [Fact]
    public void EveryTenantQuery_IsSentWithTheTenantCondition()
    {
        TestTenant tenant = TestTenant.For(Guid.NewGuid());
        using CaseDbContext cases = CaseDbContext.Create(Offline, tenant);
        using CfgDbContext cfg = CfgDbContext.Create(Offline, tenant);
        using ClmDbContext claims = ClmDbContext.Create(Offline, tenant);
        using DocDbContext doc = DocDbContext.Create(Offline, tenant);
        using AsmDbContext asm = AsmDbContext.Create(Offline, tenant);
        using AudDbContext aud = AudDbContext.Create(Offline, tenant);
        using OperationsDbContext ops = OperationsDbContext.Create(Offline, tenant);
        using NtfDbContext ntf = NtfDbContext.Create(Offline, tenant);

        string[] queries =
        [
            asm.BodilyEvents.ToQueryString(),
            asm.Offers.ToQueryString(),
            asm.Assignments.ToQueryString(),
            asm.Declines.ToQueryString(),
            asm.AssignmentProgressChanges.ToQueryString(),
            asm.ReportVersions.ToQueryString(),
            asm.ReportAttachments.ToQueryString(),
            cases.CaseRecords.ToQueryString(),
            cases.CaseHistory.ToQueryString(),
            cases.CaseVehicles.ToQueryString(),
            cases.CaseParties.ToQueryString(),
            cases.CasePartyRoles.ToQueryString(),
            cases.Intakes.ToQueryString(),
            cases.IntakeDecisions.ToQueryString(),
            cases.PersonalCaseGrants.ToQueryString(),
            cases.Representations.ToQueryString(),
            cases.CaseInsurancePolicies.ToQueryString(),
            cases.CaseReviews.ToQueryString(),
            cases.CaseDuplicates.ToQueryString(),
            cfg.Profiles.ToQueryString(),
            cfg.Publications.ToQueryString(),
            claims.Requests.ToQueryString(),
            claims.Versions.ToQueryString(),
            claims.Allocations.ToQueryString(),
            claims.AmountDecisions.ToQueryString(),
            claims.DraftItems.ToQueryString(),
            claims.Payments.ToQueryString(),
            claims.PaymentDiscrepancies.ToQueryString(),
            claims.DiscrepancyResolutions.ToQueryString(),
            claims.DiscrepancyInvestigations.ToQueryString(),
            claims.PaymentVersions.ToQueryString(),
            claims.Referrals.ToQueryString(),
            claims.ReviewEvents.ToQueryString(),
            claims.Objections.ToQueryString(),
            claims.Dispositions.ToQueryString(),
            claims.ObjectionReviews.ToQueryString(),
            doc.DocumentRequests.ToQueryString(),
            doc.DocumentRequestItems.ToQueryString(),
            doc.DocumentRequestItemReviews.ToQueryString(),
            doc.DocumentRequestSubmissions.ToQueryString(),
            doc.Documents.ToQueryString(),
            doc.DocumentVersions.ToQueryString(),
            doc.FileObjects.ToQueryString(),
            aud.AuditEnvelopes.ToQueryString(),
            ops.TechnicalReceipts.ToQueryString(),
            ntf.Notifications.ToQueryString(),
        ];

        Assert.All(queries, sql =>
        {
            Assert.Contains("WHERE", sql, StringComparison.Ordinal);
            Assert.Contains("[OwnerTenantId] = @", sql, StringComparison.Ordinal);
            Assert.Contains(tenant.Context!.TenantId.ToString(), sql, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task Save_ForAnotherTenant_IsRefusedBeforeReachingTheDatabase()
    {
        Broker other = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await using CaseDbContext cases = CaseDbContext.Create(Offline, TestTenant.For(Guid.NewGuid()));
        cases.Add(NewDraftCase(other));

        await AssertRefusedAsync(cases);
    }

    [Fact]
    public async Task Save_WithoutATenant_IsRefused()
    {
        await using DocDbContext doc = DocDbContext.Create(Offline);
        doc.Add(NewQuarantinedFile(Guid.NewGuid(), Guid.NewGuid()));

        await AssertRefusedAsync(doc);
    }

    [Theory]
    [InlineData(EntityState.Modified)]
    [InlineData(EntityState.Deleted)]
    public async Task BrandPublication_CannotBeRewrittenInItsOwnTenant(EntityState state)
    {
        Guid tenantId = Guid.NewGuid();
        await using CfgDbContext config = CfgDbContext.Create(Offline, TestTenant.For(tenantId));
        var publication = new BrandPublication { OwnerTenantId = tenantId, Version = 1 };
        config.Entry(publication).State = state;

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => config.SaveChangesAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Brand publication history is append-only.", refusal.Message);
    }

    private static async Task AssertRefusedAsync(DbContext context)
    {
        InvalidOperationException refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => context.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.StartsWith("Tenant isolation:", refusal.Message, StringComparison.Ordinal);
    }
}
