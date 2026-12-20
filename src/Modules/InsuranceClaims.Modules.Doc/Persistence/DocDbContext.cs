using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Doc.Persistence;

internal sealed class DocDbContext(DbContextOptions<DocDbContext> options, ICurrentTenant? currentTenant)
    : DbContext(options)
{
    internal const string TablePrefix = "Doc_";
    private readonly Guid? personalTenantId;

    internal DocDbContext(DbContextOptions<DocDbContext> options, PersonalSessionScope personal)
        : this(options, (ICurrentTenant?)null) => personalTenantId = personal.TenantId;

    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentVersion> DocumentVersions => Set<DocumentVersion>();
    public DbSet<FileObject> FileObjects => Set<FileObject>();

    public DbSet<DocumentRequest> DocumentRequests => Set<DocumentRequest>();
    public DbSet<DocumentRequestItem> DocumentRequestItems => Set<DocumentRequestItem>();
    public DbSet<DocumentRequestItemReview> DocumentRequestItemReviews => Set<DocumentRequestItemReview>();
    public DbSet<DocumentRequestSubmission> DocumentRequestSubmissions => Set<DocumentRequestSubmission>();

    /// <summary>Null until a tenant is established; queries then return nothing and saves are refused.</summary>
    private Guid? CurrentTenantId => currentTenant?.Context?.TenantId ?? personalTenantId;

    /// <summary>A context without a tenant, for migrations and checks that need none.</summary>
    internal static DocDbContext Create(string connectionString, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<DocDbContext>(connectionString, TablePrefix), tenant);

    internal static DocDbContext Create(DbConnection connection, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<DocDbContext>(connection, TablePrefix), tenant);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        CheckChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        CheckChanges();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void CheckChanges()
    {
        TenantIsolation.EnsureWritesStayInTenant(ChangeTracker, CurrentTenantId);
        if (ChangeTracker.Entries<DocumentRequestItemReview>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Document item reviews are append-only.");
        }
        if (ChangeTracker.Entries<DocumentRequestSubmission>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Document request submissions are append-only.");
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Document>(document =>
        {
            document.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.DocumentId });
            document.HasIndex(x => new { x.OwnerTenantId, x.CaseId, x.SourceAssignmentId })
                .HasFilter("[SourceAssignmentId] IS NOT NULL");
            document.Property(x => x.DocumentId).ValueGeneratedNever();
            document.Property(x => x.DocumentCategory).IsCode(64);
            document.Property(x => x.RowVersion).IsRowVersion();
            // The foreign key for CurrentVersionId closes a cycle, so the migration adds it by hand.
        });

        modelBuilder.Entity<DocumentVersion>(version =>
        {
            version.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.DocumentId, x.VersionId });
            version.Property(x => x.VersionId).ValueGeneratedNever();
            version.Property(x => x.VersionDisposition).IsCode();
            version.Property(x => x.DisplayName).HasMaxLength(260);
            version.HasOne<Document>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.DocumentId });
            version.HasOne<FileObject>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.FileId });
            version.HasOne<DocumentVersion>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.DocumentId, x.PriorVersionId });
            // One stored object belongs to at most one version.
            version.HasIndex(x => new { x.OwnerTenantId, x.CaseId, x.FileId }).IsUnique();
            version.ToTable(t => t.HasCheckConstraint(
                "CK_Doc_DocumentVersion_Disposition",
                "[VersionDisposition] IN ('Current','Historical','Voided')"));
        });

        modelBuilder.Entity<FileObject>(file =>
        {
            file.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.FileId });
            file.Property(x => x.FileId).ValueGeneratedNever();
            file.Property(x => x.StorageRef).HasMaxLength(256).IsUnicode(false)
                .UseCollation("Latin1_General_100_BIN2");
            file.Property(x => x.ValidatedMediaType).HasMaxLength(127).IsUnicode(false);
            file.Property(x => x.ContentSha256).IsDigest();
            file.Property(x => x.InspectionEvidenceRef).HasMaxLength(256).IsUnicode(false);
            file.Property(x => x.AvailabilityState).IsCode();
            file.Property(x => x.RowVersion).IsRowVersion();
            file.HasIndex(x => x.StorageRef).IsUnique();
            file.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Doc_FileObject_State",
                    "[AvailabilityState] IN ('Reserved','Inspecting','Available','Quarantined','Missing','Failed')");
                t.HasCheckConstraint("CK_Doc_FileObject_Length", "[ByteLength] IS NULL OR [ByteLength] >= 0");
                // Fail closed: a file cannot become deliverable without inspection evidence (ADR-210).
                t.HasCheckConstraint("CK_Doc_FileObject_AvailableIsInspected",
                    "[AvailabilityState] <> 'Available' OR ([ByteLength] IS NOT NULL AND [ValidatedMediaType] IS NOT NULL AND [ContentSha256] IS NOT NULL AND [InspectionEvidenceRef] IS NOT NULL)");
            });
        });

        modelBuilder.Entity<DocumentRequest>(request =>
        {
            request.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId });
            request.Property(x => x.RequestId).ValueGeneratedNever();
            request.Property(x => x.State).IsCode();
            request.Property(x => x.CancellationReason).HasMaxLength(500);
            request.Property(x => x.RowVersion).IsRowVersion();
            request.HasIndex(x => new { x.OwnerTenantId, x.CaseId, x.CreatedAt });
            request.HasIndex(x => new { x.OwnerTenantId, x.CaseId, x.SourceAssignmentId })
                .HasFilter("[SourceAssignmentId] IS NOT NULL");
            // The foreign key to the case crosses the module boundary, so the migration adds it by hand.
            request.ToTable(t => t.HasCheckConstraint(
                "CK_Doc_DocumentRequest_State",
                "([State] = 'Open' AND [CancelledAt] IS NULL) OR ([State] = 'Cancelled' AND [CancelledAt] IS NOT NULL AND [CancellationReason] IS NOT NULL)"));
        });

        modelBuilder.Entity<DocumentRequestItem>(item =>
        {
            item.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ItemId });
            item.Property(x => x.ItemId).ValueGeneratedNever();
            item.Property(x => x.Description).HasMaxLength(500);
            item.Property(x => x.Category).IsCode(64);
            item.HasOne<DocumentRequest>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DocumentRequestItemReview>(review =>
        {
            review.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ItemId, x.Sequence });
            review.Property(x => x.Sequence).ValueGeneratedNever();
            review.Property(x => x.Outcome).IsCode();
            review.Property(x => x.Reason).HasMaxLength(500);
            review.HasOne<DocumentRequestItem>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ItemId });
            review.HasOne<DocumentVersion>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.DocumentId, x.VersionId });
            review.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            review.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Doc_DocumentRequestItemReview_Outcome", "[Outcome] IN ('Accepted','CorrectionRequired','Rejected')");
                t.HasCheckConstraint("CK_Doc_DocumentRequestItemReview_Sequence", "[Sequence] > 0");
                t.HasCheckConstraint("CK_Doc_DocumentRequestItemReview_Reason", "LEN([Reason]) > 0");
            });
        });

        modelBuilder.Entity<DocumentRequestSubmission>(submission =>
        {
            submission.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ItemId, x.Sequence });
            submission.Property(x => x.Sequence).ValueGeneratedNever();
            submission.HasOne<DocumentRequestItem>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ItemId })
                .OnDelete(DeleteBehavior.Restrict);
            submission.HasOne<DocumentVersion>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.DocumentId, x.VersionId })
                .OnDelete(DeleteBehavior.Restrict);
            submission.HasIndex(x => new { x.OwnerTenantId, x.CaseId, x.DocumentId, x.VersionId }).IsUnique();
            submission.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            submission.ToTable(t => t.HasCheckConstraint("CK_Doc_DocumentRequestSubmission_Sequence", "[Sequence] > 0"));
        });

        // Every read of tenant data is limited to the current tenant (AC-T032-03).
        modelBuilder.Entity<Document>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<DocumentVersion>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<FileObject>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);

        modelBuilder.Entity<DocumentRequest>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<DocumentRequestItem>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class DocDbContextFactory : IDesignTimeDbContextFactory<DocDbContext>
{
    public DocDbContext CreateDbContext(string[] args) =>
        DocDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
