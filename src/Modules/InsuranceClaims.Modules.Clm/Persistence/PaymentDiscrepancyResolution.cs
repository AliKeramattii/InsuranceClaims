using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed partial class ClmDbContext
{
    public DbSet<ClaimPaymentDiscrepancyResolution> DiscrepancyResolutions => Set<ClaimPaymentDiscrepancyResolution>();
    public DbSet<ClaimPaymentDiscrepancyInvestigation> DiscrepancyInvestigations => Set<ClaimPaymentDiscrepancyInvestigation>();

    internal IQueryable<ClaimPaymentDiscrepancy> OpenDiscrepancies(Guid? caseId = null) =>
        PaymentDiscrepancies.Where(report => (caseId == null || report.CaseId == caseId) && report.State == "Open"
            && !DiscrepancyResolutions.Any(decision => decision.CaseId == report.CaseId && decision.RequestId == report.RequestId
                && decision.PaymentId == report.PaymentId && decision.DiscrepancyId == report.DiscrepancyId));

    private void ConfigureDiscrepancyResolution(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClaimPaymentDiscrepancyInvestigation>(investigation =>
        {
            investigation.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.DiscrepancyId });
            investigation.Property(x => x.Reason).HasMaxLength(500);
            investigation.HasOne<ClaimPaymentDiscrepancy>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.DiscrepancyId });
            investigation.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            investigation.ToTable(t => t.HasCheckConstraint("CK_Clm_ClaimPaymentDiscrepancyInvestigation_Reason", "LEN([Reason]) > 0"));
        });
        modelBuilder.Entity<ClaimPaymentDiscrepancyResolution>(resolution =>
        {
            resolution.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.DiscrepancyId });
            resolution.Property(x => x.Reason).HasMaxLength(500);
            resolution.HasOne<ClaimPaymentDiscrepancy>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.DiscrepancyId });
            resolution.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            resolution.ToTable(t => t.HasCheckConstraint("CK_Clm_ClaimPaymentDiscrepancyResolution_Reason", "LEN([Reason]) > 0"));
        });
    }
}

internal sealed class ClaimPaymentDiscrepancyInvestigation
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public Guid PaymentId { get; set; }
    public Guid DiscrepancyId { get; set; }
    public required string Reason { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public Guid StartedByAccountId { get; set; }
}

internal sealed class ClaimPaymentDiscrepancyResolution
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public Guid PaymentId { get; set; }
    public Guid DiscrepancyId { get; set; }
    public Guid EvidenceDocumentId { get; set; }
    public Guid EvidenceVersionId { get; set; }
    public required string Reason { get; set; }
    public DateTimeOffset ResolvedAt { get; set; }
    public Guid ResolvedByAccountId { get; set; }
}
