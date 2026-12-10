using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Data.Configurations
{
    public class DocumentVersionConfiguration : IEntityTypeConfiguration<DocumentVersion>
    {
        public void Configure(EntityTypeBuilder<DocumentVersion> entity)
        {
            entity.HasKey(e => e.document_version_id).HasName("PRIMARY");

            entity
                .ToTable("sigocalco_library_document_version")
                .UseCollation("utf8mb4_0900_ai_ci");

            entity.HasIndex(e => e.document_version_uuid, "uk_library_document_version_uuid").IsUnique();

            entity.HasIndex(e => new { e.document_id, e.version_number }, "uk_library_document_version_number").IsUnique();

            entity.HasIndex(e => e.object_key, "uk_library_document_version_object_key").IsUnique();

            entity.HasIndex(e => e.created_by, "idx_library_dv_created_by");

            entity.HasIndex(e => e.deleted_at, "idx_library_dv_deleted_at");

            entity.Property(e => e.document_version_uuid)
                .HasColumnType("char(36)");

            entity.Property(e => e.version_number)
                .HasColumnType("int unsigned");

            entity.Property(e => e.document_name)
                .HasMaxLength(255);

            entity.Property(e => e.object_key)
                .HasMaxLength(512)
                .UseCollation("utf8mb4_bin");

            entity.Property(e => e.content_type)
                .HasMaxLength(150);

            entity.Property(e => e.file_size)
                .HasColumnType("int unsigned");

            entity.Property(e => e.created_by_name)
                .HasMaxLength(250);

            entity.Property(e => e.created_at)
                .HasPrecision(6)
                .HasDefaultValueSql("CURRENT_TIMESTAMP(6)");

            entity.Property(e => e.deleted_by_name)
                .HasMaxLength(250);

            entity.Property(e => e.deleted_at)
                .HasPrecision(6);

            entity.HasOne(d => d.document).WithMany(p => p.documentVersions)
                .HasForeignKey(d => d.document_id)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_library_document_version_document");
        }
    }
}