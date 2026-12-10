namespace Library.Domain.Dtos
{
    public class DocumentFileDto
    {
        public string document_name { get; set; } = null!;
        public Stream content { get; set; } = null!;
        public string content_type { get; set; } = "application/octet-stream";
    }
}