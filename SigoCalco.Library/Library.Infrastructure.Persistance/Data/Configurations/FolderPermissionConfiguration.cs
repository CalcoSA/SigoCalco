using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Data.Configurations
{
    public class FolderPermissionConfiguration : IEntityTypeConfiguration<FolderPermission>
    {
        public void Configure(EntityTypeBuilder<FolderPermission> entity)
        {
            entity.HasKey(e => e.folder_permission_id).HasName("PRIMARY");

            entity
                .ToTable("sigocalco_library_folder_permission")
                .UseCollation("utf8mb4_0900_ai_ci");

            entity.HasIndex(e => e.permission_id, "idx_library_fp_permission");

            entity.HasIndex(e => new { e.folder_id, e.permission_id }, "uk_library_folder_permission").IsUnique();

            entity.Property(e => e.access_mode)
                .HasDefaultValueSql("'INHERIT'")
                .HasColumnType("enum('INHERIT','ALL','SELECTED','NONE')");
            entity.Property(e => e.created_at)
                .HasMaxLength(6)
                .HasDefaultValueSql("CURRENT_TIMESTAMP(6)");
            entity.Property(e => e.updated_at).HasMaxLength(6);

            entity.HasOne(d => d.folder).WithMany(p => p.folderPermissions)
                .HasForeignKey(d => d.folder_id)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_library_fp_folder");

            entity.HasOne(d => d.permission).WithMany(p => p.folderPermissions)
                .HasForeignKey(d => d.permission_id)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_library_fp_permission");
        }
    }
}