using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed partial class ClmDbContext
{
    public DbSet<ClaimDisposition> Dispositions => Set<ClaimDisposition>();

    private void ConfigureClaimDisposition(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClaimDisposition>(disposition =>
        {
            disposition.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber });
            disposition.Property(x => x.Outcome).IsCode();
            disposition.Property(x => x.Reason).HasMaxLength(500);
            disposition.HasOne<ClaimVersion>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber });
            disposition.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            disposition.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Clm_ClaimDisposition_Outcome", "[Outcome] IN ('Settled', 'ZeroApproved', 'FinalRejectionResolved', 'Cancelled')");
                t.HasCheckConstraint("CK_Clm_ClaimDisposition_Reason", "LEN([Reason]) > 0");
            });
        });
    }

    internal IQueryable<ClaimObjection> OpenObjections(Guid caseId) =>
        Objections.Where(objection => objection.CaseId == caseId && !ObjectionReviews
            .Where(review => review.ReferralId == objection.ReferralId && review.ObjectionId == objection.ObjectionId)
            .OrderByDescending(review => review.Sequence).Take(1)
            .Any(review => review.State == "Invalid" || review.State == "Resolved"));
}

internal sealed class ClaimDisposition
{
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public int ClaimVersionNumber { get; set; }
    public required string Outcome { get; set; }
    public required string Reason { get; set; }
    public Guid EvidenceDocumentId { get; set; }
    public Guid EvidenceVersionId { get; set; }
    public Guid ActorAccountId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
