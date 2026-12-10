using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Data.Configurations
{
    public class FolderConfiguration : IEntityTypeConfiguration<Folder>
    {
        public void Configure(EntityTypeBuilder<Folder> entity)
        {
            entity.HasKey(e => e.folder_id).HasName("PRIMARY");

            entity
                .ToTable("sigocalco_library_folder")
                .UseCollation("utf8mb4_0900_ai_ci");

            entity.HasIndex(e => e.created_by, "idx_library_folder_created_by");

            entity.HasIndex(e => e.deleted_at, "idx_library_folder_deleted_at");

            entity.Property(e => e.deleted_by_name).HasMaxLength(250);

            entity.HasIndex(e => e.folder_name, "idx_library_folder_name");

            entity.HasIndex(e => new { e.parent_folder_id, e.folder_name }, "uk_library_folder_parent_name").IsUnique();

            entity.HasIndex(e => e.folder_uuid, "uk_library_folder_uuid").IsUnique();

            entity.Property(e => e.created_at)
                .HasMaxLength(6)
                .HasDefaultValueSql("CURRENT_TIMESTAMP(6)");
            entity.Property(e => e.deleted_at).HasMaxLength(6);
            entity.Property(e => e.folder_name).HasMaxLength(150);
            entity.Property(e => e.updated_at).HasMaxLength(6);

            entity.HasOne(d => d.parent_folder).WithMany(p => p.Inverseparent_folder)
                .HasForeignKey(d => d.parent_folder_id)
                .HasConstraintName("fk_library_folder_parent");
        }
    }
}