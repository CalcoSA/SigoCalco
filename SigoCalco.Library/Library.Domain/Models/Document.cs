namespace Library.Domain.Models
{
    public partial class Document
    {
        public int document_id { get; set; }
        public Guid document_uuid { get; set; }
        public int folder_id { get; set; }
        public string document_name { get; set; } = null!;
        public int created_by { get; set; }
        public string? created_by_name { get; set; }
        public DateTime created_at { get; set; }
        public int? updated_by { get; set; }
        public string? updated_by_name { get; set; }
        public DateTime? updated_at { get; set; }
        public int? deleted_by { get; set; }
        public string? deleted_by_name { get; set; }
        public DateTime? deleted_at { get; set; }
        public virtual Folder folder { get; set; } = null!;
        public virtual ICollection<DocumentVersion> documentVersions { get; set; } = new List<DocumentVersion>();
    }
}