namespace Library.Domain.Dtos
{
    public class FolderDto
    {
        public int folder_id { get; set; }
        public Guid folder_uuid { get; set; }
        public int? parent_folder_id { get; set; }
        public string folder_name { get; set; } = null!;
        public int? created_by { get; set; }
        public DateTime created_at { get; set; }
        public int? updated_by { get; set; }
        public DateTime? updated_at { get; set; }
        public List<string> effective_permissions { get; set; } = new();
    }
}