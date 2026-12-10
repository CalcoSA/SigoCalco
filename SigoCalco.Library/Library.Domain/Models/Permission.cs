namespace Library.Domain.Models
{
    public partial class Permission
    {
        public int permission_id { get; set; }
        public string permission_name { get; set; } = null!;
        public virtual ICollection<FolderPermission> folderPermissions { get; set; } = new List<FolderPermission>();
        public virtual ICollection<RolePermission> rolePermissions { get; set; } = new List<RolePermission>();
    }
}