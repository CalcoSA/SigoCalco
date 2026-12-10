namespace Library.Domain.Dtos
{
    public class DocumentVersionDetailDto
    {
        public int document_version_id { get; set; }
        public Guid document_version_uuid { get; set; }
        public int document_id { get; set; }
        public uint version_number { get; set; }
        public string document_name { get; set; } = null!;
        public string format { get; set; } = null!;
        public string content_type { get; set; } = null!;
        public uint file_size { get; set; }
        public int created_by { get; set; }
        public string? created_by_name { get; set; }
        public DateTime created_at { get; set; }
    }
}