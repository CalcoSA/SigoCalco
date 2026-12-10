using Library.Domain.Models;

namespace Library.Domain.Interfaces
{
    public interface IDocumentRepository : IRepository<Document>
    {
        Task<List<DocumentVersion>> GetByFolderId(int folderId);
        Task<DocumentVersion?> GetVersionById(int documentVersionId);
        Task<Document?> GetDetailById(int documentId);
        Task<bool> ExistsByName(int folderId, string documentName);
        Task CreateDocument(Document document, Log log);
        Task CreateVersion(DocumentVersion version, int folderId, Log log);
        Task<int> DeleteVersion(int documentId, int folderId, int documentVersionId, int userId, string? userName, DateTime deletedAt, DateTime expiresAt, Log log);
    }
}