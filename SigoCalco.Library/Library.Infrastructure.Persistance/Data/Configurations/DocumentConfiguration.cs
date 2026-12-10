using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Data.Configurations
{
    public class DocumentConfiguration : IEntityTypeConfiguration<Document>
    {
        public void Configure(EntityTypeBuilder<Document> entity)
        {
            entity.HasKey(e => e.document_id).HasName("PRIMARY");

            entity
                .ToTable("sigocalco_library_document")
                .UseCollation("utf8mb4_0900_ai_ci");

            entity.HasIndex(e => e.deleted_at, "idx_library_document_deleted_at");

            entity.HasIndex(e => new { e.folder_id, e.document_name }, "uk_library_document_folder_name").IsUnique();

            entity.HasIndex(e => e.document_uuid, "uk_library_document_uuid").IsUnique();

            entity.Property(e => e.document_uuid)
                .HasColumnType("char(36)");

            entity.Property(e => e.document_name)
                .HasMaxLength(255);

            entity.Property(e => e.created_by_name)
                .HasMaxLength(250);

            entity.Property(e => e.created_at)
                .HasPrecision(6)
                .HasDefaultValueSql("CURRENT_TIMESTAMP(6)");

            entity.Property(e => e.updated_by_name)
                .HasMaxLength(250);

            entity.Property(e => e.updated_at)
                .HasPrecision(6);

            entity.Property(e => e.deleted_by_name)
                .HasMaxLength(250);

            entity.Property(e => e.deleted_at)
                .HasPrecision(6);

            entity.HasOne(d => d.folder).WithMany(p => p.documents)
                .HasForeignKey(d => d.folder_id)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_library_document_folder");
        }
    }
}