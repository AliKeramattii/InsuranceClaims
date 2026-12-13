using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed partial class ClmDbContext
{
    public DbSet<ClaimObjection> Objections => Set<ClaimObjection>();

    private void ConfigureObjectionModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClaimObjection>(objection =>
        {
            objection.HasKey(x => new { x.OwnerTenantId, x.ReferralId, x.ObjectionId });
            objection.Property(x => x.ObjectionId).ValueGeneratedNever();
            objection.Property(x => x.Reason).HasMaxLength(500);
            objection.HasOne<ClaimReviewEvent>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.ReferralId, x.ResponseSequence });
            objection.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            objection.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Clm_ClaimObjection_Response", "[ResponseSequence] = 2");
                t.HasCheckConstraint("CK_Clm_ClaimObjection_Reason", "LEN([Reason]) > 0");
                t.HasCheckConstraint("CK_Clm_ClaimObjection_EvidencePair",
                    "([EvidenceDocumentId] IS NULL AND [EvidenceVersionId] IS NULL) OR ([EvidenceDocumentId] IS NOT NULL AND [EvidenceVersionId] IS NOT NULL)");
            });
        });
    }
}

internal sealed class ClaimObjection
{
    public Guid OwnerTenantId { get; set; }
    public Guid ReferralId { get; set; }
    public Guid ObjectionId { get; set; }
    public int ResponseSequence { get; set; } = 2;
    public required string Reason { get; set; }
    public Guid CaseId { get; set; }
    public Guid? EvidenceDocumentId { get; set; }
    public Guid? EvidenceVersionId { get; set; }
    public Guid RecordedByAccountId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
