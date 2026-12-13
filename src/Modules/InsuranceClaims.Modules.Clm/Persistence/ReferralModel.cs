using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed partial class ClmDbContext
{
    public DbSet<ClaimReferral> Referrals => Set<ClaimReferral>();

    private void ConfigureReferralModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClaimReferral>(referral =>
        {
            referral.HasKey(x => x.ReferralId);
            referral.Property(x => x.ReferralId).ValueGeneratedNever();
            referral.HasIndex(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber }).IsUnique();
            referral.HasIndex(x => new { x.InsurerOrganizationId, x.SubmittedAt, x.ReferralId })
                .IsDescending(false, true, false);
            referral.HasOne<ClaimVersion>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber });
            referral.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        });
    }
}

internal sealed class ClaimReferral
{
    public Guid ReferralId { get; set; }
    public Guid OwnerTenantId { get; set; }
    public Guid CaseId { get; set; }
    public Guid RequestId { get; set; }
    public int ClaimVersionNumber { get; set; }
    public Guid InsurerOrganizationId { get; set; }
    public Guid RelationshipId { get; set; }
    public Guid RelationshipProposalVersionId { get; set; }
    public Guid CoverageEvidenceDocumentId { get; set; }
    public Guid CoverageEvidenceVersionId { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
}
