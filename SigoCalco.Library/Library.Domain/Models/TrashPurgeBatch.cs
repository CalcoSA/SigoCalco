namespace Library.Domain.Models
{
    public class TrashPurgeBatch
    {
        public int TrashId { get; set; }
        public List<int> TrashIds { get; set; } = new();
        public List<Folder> Folders { get; set; } = new();
        public List<Document> Documents { get; set; } = new();
        public List<DocumentVersion> Versions { get; set; } = new();
    }
}