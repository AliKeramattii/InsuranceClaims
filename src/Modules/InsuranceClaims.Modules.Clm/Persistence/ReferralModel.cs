using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed partial class ClmDbContext
{
    public DbSet<ClaimReferral> Referrals => Set<ClaimReferral>();
    public DbSet<ClaimReviewEvent> ReviewEvents => Set<ClaimReviewEvent>();

    private void ConfigureReferralModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClaimReferral>(referral =>
        {
            referral.HasKey(x => x.ReferralId);
            referral.HasAlternateKey(x => new { x.OwnerTenantId, x.ReferralId });
            referral.Property(x => x.ReferralId).ValueGeneratedNever();
            referral.HasIndex(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber }).IsUnique();
            referral.HasIndex(x => new { x.InsurerOrganizationId, x.SubmittedAt, x.ReferralId })
                .IsDescending(false, true, false);
            referral.HasOne<ClaimVersion>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber });
            referral.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        });
        modelBuilder.Entity<ClaimReviewEvent>(review =>
        {
            review.HasKey(x => new { x.OwnerTenantId, x.ReferralId, x.Sequence });
            review.HasOne<ClaimReferral>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.ReferralId })
                .HasPrincipalKey(x => new { x.OwnerTenantId, x.ReferralId });
            review.Property(x => x.Outcome).IsCode();
            review.Property(x => x.Reason).HasMaxLength(500);
            review.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            review.ToTable(t => t.HasCheckConstraint("CK_Clm_ClaimReviewEvent_Outcome", """
                ([Sequence] = 1 AND [Outcome] = 'UnderReview' AND [Reason] IS NULL)
                OR ([Sequence] = 2 AND ([Outcome] = 'Accepted'
                    OR ([Outcome] IN ('RequiresCorrection','AwaitingReassessment','CorrectableRejection','FinalRejection')
                        AND [Reason] IS NOT NULL AND LEN([Reason]) > 0)))
                """));
        });
    }
}

internal sealed class ClaimReviewEvent
{
    public Guid OwnerTenantId { get; set; }
    public Guid ReferralId { get; set; }
    public int Sequence { get; set; }
    public required string Outcome { get; set; }
    public string? Reason { get; set; }
    public Guid ActorAccountId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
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
