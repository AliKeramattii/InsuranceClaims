using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed partial class ClmDbContext
{
    public DbSet<RecipientAllocation> Allocations => Set<RecipientAllocation>();
    public DbSet<ClaimAmountDecision> AmountDecisions => Set<ClaimAmountDecision>();
    public DbSet<ClaimPayment> Payments => Set<ClaimPayment>();
    public DbSet<ClaimPaymentVersion> PaymentVersions => Set<ClaimPaymentVersion>();
    public DbSet<ClaimPaymentDiscrepancy> PaymentDiscrepancies => Set<ClaimPaymentDiscrepancy>();

    internal IQueryable<ClaimPaymentVersion> CurrentPaymentVersions(Guid caseId) =>
        CurrentPaymentVersions(PaymentVersions.Where(x => x.CaseId == caseId));

    internal static IQueryable<ClaimPaymentVersion> CurrentPaymentVersions(IQueryable<ClaimPaymentVersion> versions) =>
        versions.Where(version => !versions.Any(later => later.OwnerTenantId == version.OwnerTenantId
            && later.CaseId == version.CaseId && later.RequestId == version.RequestId
            && later.PaymentId == version.PaymentId && later.VersionNumber > version.VersionNumber));

    internal IQueryable<ClaimAmountDecision> CurrentAmountDecisions(Guid caseId)
    {
        var decisions = AmountDecisions.Where(x => x.CaseId == caseId);
        return decisions.Where(decision => !decisions.Any(later =>
            later.RequestId == decision.RequestId && later.VersionNumber > decision.VersionNumber));
    }

    // A previously counted payment remains in the ledger totals. Without approved continuity
    // evidence, a different decision or recipient is a blocker for a new settlement.
    internal IQueryable<ClaimPaymentVersion> PaymentsNeedingBasisReview(Guid caseId)
    {
        var approvals = CurrentAmountDecisions(caseId);
        var versions = Versions.Where(x => x.CaseId == caseId);
        return CurrentPaymentVersions(caseId).Where(payment => payment.State == "Valid"
            && approvals.Any(approval => approval.RequestId == payment.RequestId)
            && !approvals.Any(approval => approval.RequestId == payment.RequestId
                && approval.VersionNumber == payment.AmountDecisionVersionNumber
                && versions.Any(version => version.RequestId == approval.RequestId
                    && version.VersionNumber == approval.ClaimVersionNumber
                    && version.RecipientPartyId != null
                    && (Allocations.Any(x => x.CaseId == caseId && x.RequestId == approval.RequestId
                            && x.DecisionVersion == approval.VersionNumber)
                        ? Allocations.Any(x => x.CaseId == caseId && x.RequestId == approval.RequestId
                            && x.DecisionVersion == approval.VersionNumber && x.PartyId == payment.RecipientPartyId)
                        : version.RecipientPartyId == payment.RecipientPartyId)
                    && !versions.Any(later => later.RequestId == version.RequestId
                        && later.VersionNumber > version.VersionNumber))));
    }

    internal IQueryable<RecipientAllocation> UnsettledShares(Guid caseId)
    {
        var decisions = CurrentAmountDecisions(caseId);
        var valid = CurrentPaymentVersions(caseId).Where(x => x.State == "Valid");
        return Allocations.Where(x => x.CaseId == caseId && decisions.Any(d =>
                d.RequestId == x.RequestId && d.VersionNumber == x.DecisionVersion)
            && x.AmountRials != valid.Where(p => p.RequestId == x.RequestId
                && p.AmountDecisionVersionNumber == x.DecisionVersion && p.RecipientPartyId == x.PartyId)
                .Sum(p => p.AmountRials));
    }

    private void ConfigureFinancialModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RecipientAllocation>(share =>
        {
            share.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.DecisionVersion, x.PartyId });
            share.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            share.Property(x => x.AmountRials).HasPrecision(19, 0);
            share.HasOne<ClaimAmountDecision>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.DecisionVersion });
            share.ToTable(t => t.HasCheckConstraint("CK_Clm_RecipientAllocation_Positive", "[AmountRials] > 0"));
        });
        modelBuilder.Entity<ClaimAmountDecision>(decision =>
        {
            decision.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.VersionNumber });
            decision.Property(x => x.AmountRials).HasPrecision(19, 0);
            decision.HasOne<ClaimVersion>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber });
            decision.HasOne<ClaimReviewEvent>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.ReferralId, x.ResponseSequence });
            decision.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            decision.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Clm_ClaimAmountDecision_Version", "[VersionNumber] > 0");
                t.HasCheckConstraint("CK_Clm_ClaimAmountDecision_Amount", "[AmountRials] >= 0");
                t.HasCheckConstraint("CK_Clm_ClaimAmountDecision_Evidence", """
                    ([ReferralId] IS NULL AND [ResponseSequence] IS NULL AND [EvidenceDocumentId] IS NULL AND [EvidenceVersionId] IS NULL)
                    OR ([ReferralId] IS NOT NULL AND [ResponseSequence] IS NOT NULL AND [ResponseSequence] = 2
                        AND [EvidenceDocumentId] IS NOT NULL AND [EvidenceVersionId] IS NOT NULL)
                    """);
            });
        });

        modelBuilder.Entity<ClaimPayment>(payment =>
        {
            payment.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId });
            payment.HasOne<ClaimRequest>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId });
            payment.Property(x => x.VerifiedExternalReferenceKey).HasMaxLength(200);
            payment.HasIndex(x => new { x.PayerOrganizationId, x.VerifiedExternalReferenceKey })
                .IsUnique().HasFilter("[VerifiedExternalReferenceKey] IS NOT NULL")
                .HasDatabaseName("UX_Clm_ClaimPayment_VerifiedReference");
            payment.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ClaimPaymentVersion>(version =>
        {
            version.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.VersionNumber });
            version.Property(x => x.AmountRials).HasPrecision(19, 0);
            version.Property(x => x.State).IsCode();
            version.Property(x => x.Reason).HasMaxLength(500);
            version.HasOne<ClaimPayment>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId });
            version.HasOne<ClaimAmountDecision>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.AmountDecisionVersionNumber });
            version.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            version.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Clm_ClaimPaymentVersion_Number", "[VersionNumber] > 0");
                t.HasCheckConstraint("CK_Clm_ClaimPaymentVersion_Amount", "[AmountRials] > 0");
                t.HasCheckConstraint("CK_Clm_ClaimPaymentVersion_State",
                    "[State] IN ('Valid','SuspectedDuplicate','Discrepancy','Voided')");
                t.HasCheckConstraint("CK_Clm_ClaimPaymentVersion_Receipt", """
                    ([ReceiptDocumentId] IS NULL AND [ReceiptVersionId] IS NULL)
                    OR ([ReceiptDocumentId] IS NOT NULL AND [ReceiptVersionId] IS NOT NULL)
                    """);
                t.HasCheckConstraint("CK_Clm_ClaimPaymentVersion_ValidEvidence", """
                    [State] <> 'Valid' OR ([AmountDecisionVersionNumber] IS NOT NULL
                        AND [RecipientPartyId] IS NOT NULL AND [ReceiptVersionId] IS NOT NULL)
                    """);
                t.HasCheckConstraint("CK_Clm_ClaimPaymentVersion_VoidReason",
                    "[State] <> 'Voided' OR ([Reason] IS NOT NULL AND LEN([Reason]) > 0)");
                t.HasCheckConstraint("CK_Clm_ClaimPaymentVersion_ChangeEvidence", """
                    ([ChangeEvidenceDocumentId] IS NULL AND [ChangeEvidenceVersionId] IS NULL)
                    OR ([VersionNumber] > 1 AND [ChangeEvidenceDocumentId] IS NOT NULL AND [ChangeEvidenceVersionId] IS NOT NULL
                        AND [Reason] IS NOT NULL AND LEN([Reason]) > 0)
                    """);
            });
        });

        modelBuilder.Entity<ClaimPaymentDiscrepancy>(discrepancy =>
        {
            discrepancy.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.DiscrepancyId });
            discrepancy.Property(x => x.Reason).HasMaxLength(500);
            discrepancy.Property(x => x.State).IsCode();
            discrepancy.HasOne<ClaimPaymentVersion>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.PaymentVersionNumber });
            discrepancy.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            discrepancy.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Clm_ClaimPaymentDiscrepancy_State", "[State] = 'Open'");
                t.HasCheckConstraint("CK_Clm_ClaimPaymentDiscrepancy_Reason", "LEN([Reason]) > 0");
            });
        });
    }
}

internal sealed class RecipientAllocation
{
    public Guid OwnerTenantId { get; init; }
    public Guid CaseId { get; init; }
    public Guid RequestId { get; init; }
    public int DecisionVersion { get; init; }
    public Guid PartyId { get; init; }
    public decimal AmountRials { get; init; }
    public Guid EvidenceId { get; init; }
    public Guid EvidenceVersionId { get; init; }
}

internal sealed class ClaimAmountDecision
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public int VersionNumber { get; set; }
    public int ClaimVersionNumber { get; set; }
    public decimal AmountRials { get; set; }
    public Guid? ReferralId { get; set; }
    public int? ResponseSequence { get; set; }
    public Guid? EvidenceDocumentId { get; set; }
    public Guid? EvidenceVersionId { get; set; }
    public Guid RecordedByAccountId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

internal sealed class ClaimPayment
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public Guid PaymentId { get; set; }
    public Guid PayerOrganizationId { get; set; }
    public Guid RecordingOrganizationId { get; set; }
    public string? VerifiedExternalReferenceKey { get; set; }
}

internal sealed class ClaimPaymentVersion
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public Guid PaymentId { get; set; }
    public int VersionNumber { get; set; }
    public int? AmountDecisionVersionNumber { get; set; }
    public Guid? RecipientPartyId { get; set; }
    public Guid? ReceiptDocumentId { get; set; }
    public Guid? ReceiptVersionId { get; set; }
    public Guid? ChangeEvidenceDocumentId { get; set; }
    public Guid? ChangeEvidenceVersionId { get; set; }
    public decimal AmountRials { get; set; }
    public DateOnly PaymentDate { get; set; }
    public required string State { get; set; }
    public string? Reason { get; set; }
    public Guid RecordedByAccountId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

internal sealed class ClaimPaymentDiscrepancy
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public Guid PaymentId { get; set; }
    public Guid DiscrepancyId { get; set; }
    public int PaymentVersionNumber { get; set; }
    public string State { get; set; } = "Open";
    public required string Reason { get; set; }
    public DateTimeOffset ReportedAt { get; set; }
    public Guid ReportedByAccountId { get; set; }
    public Guid ReportingOrganizationId { get; set; }
}
