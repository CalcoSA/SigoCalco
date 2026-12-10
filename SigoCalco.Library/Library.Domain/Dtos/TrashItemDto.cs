namespace Library.Domain.Dtos
{
    public class TrashItemDto
    {
        public int? trash_id { get; set; }
        public int? root_trash_id { get; set; }
        public string type { get; set; } = null!;
        public Guid uuid { get; set; }
        public string name { get; set; } = null!;
        public int? folder_id { get; set; }
        public int? parent_folder_id { get; set; }
        public int? document_id { get; set; }
        public int? document_version_id { get; set; }
        public string? document_name { get; set; }
        public string? location_name { get; set; }
        public uint? version_number { get; set; }
        public string? format { get; set; }
        public string? content_type { get; set; }
        public uint? file_size { get; set; }
        public int? created_by { get; set; }
        public string? created_by_name { get; set; }
        public DateTime created_at { get; set; }
        public int? updated_by { get; set; }
        public string? updated_by_name { get; set; }
        public DateTime? updated_at { get; set; }
        public int? deleted_by { get; set; }
        public string? deleted_by_name { get; set; }
        public DateTime? deleted_at { get; set; }
        public DateTime expires_at { get; set; }
        public string status { get; set; } = null!;
        public List<TrashItemDto> children { get; set; } = new();
    }
}