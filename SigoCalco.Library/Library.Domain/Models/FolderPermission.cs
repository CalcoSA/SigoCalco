namespace Library.Domain.Models
{
    public partial class FolderPermission
    {
        public int folder_permission_id { get; set; }
        public int folder_id { get; set; }
        public int permission_id { get; set; }
        public string access_mode { get; set; } = null!;
        public int? created_by { get; set; }
        public DateTime created_at { get; set; }
        public int? updated_by { get; set; }
        public DateTime? updated_at { get; set; }
        public virtual Folder folder { get; set; } = null!;
        public virtual Permission permission { get; set; } = null!;
        public virtual ICollection<FolderRolePermission> folderRolePermissions { get; set; } = new List<FolderRolePermission>();
    }
}