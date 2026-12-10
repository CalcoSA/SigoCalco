using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Data.Configurations
{
    public class PermissionConfiguration : IEntityTypeConfiguration<Permission>
    {
        public void Configure(EntityTypeBuilder<Permission> entity)
        {
            entity.HasKey(e => e.permission_id).HasName("PRIMARY");

            entity
                .ToTable("sigocalco_library_permission")
                .UseCollation("utf8mb4_0900_ai_ci");

            entity.HasIndex(e => e.permission_name, "uk_library_permission_name").IsUnique();

            entity.Property(e => e.permission_name).HasMaxLength(100);
        }
    }
}