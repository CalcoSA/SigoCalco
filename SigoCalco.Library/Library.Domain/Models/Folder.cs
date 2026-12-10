namespace Library.Domain.Models
{
    public partial class Folder
    {
        public int folder_id { get; set; }
        public Guid folder_uuid { get; set; }
        public int? parent_folder_id { get; set; }
        public string folder_name { get; set; } = null!;
        public int? created_by { get; set; }
        public DateTime created_at { get; set; }
        public int? updated_by { get; set; }
        public DateTime? updated_at { get; set; }
        public int? deleted_by { get; set; }
        public string? deleted_by_name { get; set; }
        public DateTime? deleted_at { get; set; }
        public virtual ICollection<Folder> Inverseparent_folder { get; set; } = new List<Folder>();
        public virtual Folder? parent_folder { get; set; }
        public virtual ICollection<Document> documents { get; set; } = new List<Document>();
        public virtual ICollection<FolderPermission> folderPermissions { get; set; } = new List<FolderPermission>();
    }
}