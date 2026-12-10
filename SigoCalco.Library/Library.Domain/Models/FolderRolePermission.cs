namespace Library.Domain.Models
{
    public partial class FolderRolePermission
    {
        public int folder_role_permission_id { get; set; }
        public int folder_permission_id { get; set; }
        public int role_id { get; set; }
        public int? created_by { get; set; }
        public DateTime created_at { get; set; }
        public virtual FolderPermission folderPermission { get; set; } = null!;
    }
}