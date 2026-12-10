namespace Library.Domain.Dtos
{
    public class DocumentDetailDto
    {
        public int document_id { get; set; }
        public Guid document_uuid { get; set; }
        public int folder_id { get; set; }
        public string folder_name { get; set; } = null!;
        public string folder_path { get; set; } = null!;
        public string document_name { get; set; } = null!;
        public int created_by { get; set; }
        public string? created_by_name { get; set; }
        public DateTime created_at { get; set; }
        public int? updated_by { get; set; }
        public string? updated_by_name { get; set; }
        public DateTime? updated_at { get; set; }
        public int total_versions { get; set; }
        public uint? current_version_number { get; set; }
        public List<DocumentVersionDetailDto> versions { get; set; } = new();
        public List<TrashedDocumentVersionDto> trashed_versions { get; set; } = new();
    }
}