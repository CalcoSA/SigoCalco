using Microsoft.EntityFrameworkCore;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Data
{
    public partial class SigoCalcoContext : DbContext
    {
        public SigoCalcoContext() { }
        public SigoCalcoContext(DbContextOptions<SigoCalcoContext> options) : base(options) { }

        public virtual DbSet<Document> documents { get; set; }
        public virtual DbSet<DocumentVersion> documentVersions { get; set; }
        public virtual DbSet<Folder> folders { get; set; }
        public virtual DbSet<FolderPermission> folderPermissions { get; set; }
        public virtual DbSet<FolderRolePermission> folderRolePermissions { get; set; }
        public virtual DbSet<Log> logs { get; set; }
        public virtual DbSet<Permission> permissions { get; set; }
        public virtual DbSet<RolePermission> rolePermissions { get; set; }
        public virtual DbSet<Trash> trash { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(SigoCalcoContext).Assembly);
        }
    }
}