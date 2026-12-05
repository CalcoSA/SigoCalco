using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Data.Configurations
{
    public class LogConfiguration : IEntityTypeConfiguration<Log>
    {
        public void Configure(EntityTypeBuilder<Log> entity)
        {
            entity.HasKey(e => e.log_id).HasName("PRIMARY");

            entity.ToTable("sigocalco_library_log");

            entity.Property(e => e.action).HasMaxLength(50);
            entity.Property(e => e.created_at)
                .HasMaxLength(6)
                .HasDefaultValueSql("CURRENT_TIMESTAMP(6)");
            entity.Property(e => e.description).HasMaxLength(500);
            entity.Property(e => e.module).HasMaxLength(100);
            entity.Property(e => e.user_name).HasMaxLength(100);
        }
    }
}