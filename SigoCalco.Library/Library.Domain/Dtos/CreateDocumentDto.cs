namespace Library.Domain.Dtos
{
    public class CreateDocumentDto
    {
        public int folder_id { get; set; }
        public string document_name { get; set; } = null!;
        public string content_type { get; set; } = null!;
        public Stream content { get; set; } = null!;
    }
}