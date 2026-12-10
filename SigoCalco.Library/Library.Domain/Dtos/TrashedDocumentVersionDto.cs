namespace Library.Domain.Dtos
{
    public class TrashedDocumentVersionDto : DocumentVersionDetailDto
    {
        public int trash_id { get; set; }
        public int? deleted_by { get; set; }
        public string? deleted_by_name { get; set; }
        public DateTime? deleted_at { get; set; }
        public DateTime expires_at { get; set; }
        public string status { get; set; } = null!;
    }
}