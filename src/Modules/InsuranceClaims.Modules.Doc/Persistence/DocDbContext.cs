using System.Data.Common;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Doc.Persistence;

internal sealed class DocDbContext(DbContextOptions<DocDbContext> options) : DbContext(options)
{
    internal const string TablePrefix = "Doc_";

    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentVersion> DocumentVersions => Set<DocumentVersion>();
    public DbSet<FileObject> FileObjects => Set<FileObject>();

    internal static DocDbContext Create(string connectionString) =>
        new(ModulePersistence.Options<DocDbContext>(connectionString, TablePrefix));

    internal static DocDbContext Create(DbConnection connection) =>
        new(ModulePersistence.Options<DocDbContext>(connection, TablePrefix));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Document>(document =>
        {
            document.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.DocumentId });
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

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class DocDbContextFactory : IDesignTimeDbContextFactory<DocDbContext>
{
    public DocDbContext CreateDbContext(string[] args) =>
        DocDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
