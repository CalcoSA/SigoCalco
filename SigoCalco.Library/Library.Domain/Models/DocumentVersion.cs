namespace Library.Domain.Models
{
    public partial class DocumentVersion
    {
        public int document_version_id { get; set; }
        public Guid document_version_uuid { get; set; }
        public int document_id { get; set; }
        public uint version_number { get; set; }
        public string document_name { get; set; } = null!;
        public string object_key { get; set; } = null!;
        public string content_type { get; set; } = null!;
        public uint file_size { get; set; }
        public int created_by { get; set; }
        public string? created_by_name { get; set; }
        public DateTime created_at { get; set; }
        public int? deleted_by { get; set; }
        public string? deleted_by_name { get; set; }
        public DateTime? deleted_at { get; set; }
        public virtual Document document { get; set; } = null!;
    }
}