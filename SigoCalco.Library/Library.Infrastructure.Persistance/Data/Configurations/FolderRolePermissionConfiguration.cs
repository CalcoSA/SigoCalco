using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Data.Configurations
{
    public class FolderRolePermissionConfiguration : IEntityTypeConfiguration<FolderRolePermission>
    {
        public void Configure(EntityTypeBuilder<FolderRolePermission> entity)
        {
            entity.HasKey(e => e.folder_role_permission_id).HasName("PRIMARY");

            entity
                .ToTable("sigocalco_library_folder_role_permission")
                .UseCollation("utf8mb4_0900_ai_ci");

            entity.HasIndex(e => e.role_id, "idx_library_frp_role");

            entity.HasIndex(e => new { e.folder_permission_id, e.role_id }, "uk_library_folder_role_permission").IsUnique();

            entity.Property(e => e.created_at)
                .HasMaxLength(6)
                .HasDefaultValueSql("CURRENT_TIMESTAMP(6)");

            entity.HasOne(d => d.folderPermission).WithMany(p => p.folderRolePermissions)
                .HasForeignKey(d => d.folder_permission_id)
                .HasConstraintName("fk_library_frp_folder_permission");
        }
    }
}