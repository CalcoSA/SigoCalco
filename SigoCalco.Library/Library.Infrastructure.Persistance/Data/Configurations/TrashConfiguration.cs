using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Data.Configurations
{
    public class TrashConfiguration : IEntityTypeConfiguration<Trash>
    {
        public void Configure(EntityTypeBuilder<Trash> entity)
        {
            entity.HasKey(e => e.trash_id).HasName("PRIMARY");

            entity
                .ToTable("sigocalco_library_trash", table =>
                {
                    table.HasCheckConstraint(
                        "chk_library_trash_item",
                        "(`folder_id` IS NOT NULL AND `document_id` IS NULL AND `document_version_id` IS NULL) OR " +
                        "(`folder_id` IS NULL AND `document_id` IS NOT NULL AND `document_version_id` IS NULL) OR " +
                        "(`folder_id` IS NULL AND `document_id` IS NULL AND `document_version_id` IS NOT NULL)");
                })
                .UseCollation("utf8mb4_0900_ai_ci");

            entity.HasIndex(e => e.folder_id,
                "uk_library_trash_folder").IsUnique();

            entity.HasIndex(e => e.document_id,
                "uk_library_trash_document").IsUnique();

            entity.HasIndex(e => e.document_version_id,
                "uk_library_trash_document_version").IsUnique();

            entity.HasIndex(
                e => new { e.root_trash_id, e.status, e.expires_at },
                "idx_library_trash_expiration");

            entity.Property(e => e.expires_at)
                .HasColumnType("datetime(6)");

            entity.Property(e => e.status)
                .HasColumnType("enum('TRASHED','PURGING','PURGE_FAILED')")
                .HasDefaultValue("TRASHED");

            entity.Property(e => e.purge_started_at)
                .HasColumnType("datetime(6)");

            entity.Property(e => e.last_error)
                .HasMaxLength(500);

            entity.HasOne(d => d.root_trash)
                .WithMany(p => p.Inverseroot_trash)
                .HasForeignKey(d => d.root_trash_id)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_library_trash_root");

            entity.HasOne(d => d.folder)
                .WithOne()
                .HasForeignKey<Trash>(d => d.folder_id)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_library_trash_folder");

            entity.HasOne(d => d.document)
                .WithOne()
                .HasForeignKey<Trash>(d => d.document_id)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_library_trash_document");

            entity.HasOne(d => d.documentVersion)
                .WithOne()
                .HasForeignKey<Trash>(d => d.document_version_id)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_library_trash_document_version");
        }
    }
}