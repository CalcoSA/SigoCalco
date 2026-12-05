using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Data.Configurations
{
    public class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
    {
        public void Configure(EntityTypeBuilder<RolePermission> entity)
        {
            entity.HasKey(e => e.role_permission_id).HasName("PRIMARY");

            entity
                .ToTable("sigocalco_library_role_permission")
                .UseCollation("utf8mb4_0900_ai_ci");

            entity.HasIndex(e => e.created_by, "idx_library_rp_created_by");

            entity.HasIndex(e => e.permission_id, "idx_library_rp_permission");

            entity.HasIndex(e => new { e.role_id, e.permission_id }, "uk_library_role_permission").IsUnique();

            entity.Property(e => e.created_at)
                .HasMaxLength(6)
                .HasDefaultValueSql("CURRENT_TIMESTAMP(6)");

            entity.HasOne(d => d.permission).WithMany(p => p.rolePermissions)
                .HasForeignKey(d => d.permission_id)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("fk_library_rp_permission");
        }
    }
}