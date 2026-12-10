using Library.Domain.Dtos;

namespace Library.Application.Interfaces
{
    public interface IDocumentApplication
    {
        Task<IEnumerable<DocumentDto>> GetByFolderId(int folderId, int roleId);
        Task<DocumentFileDto> GetFile(int documentVersionId, int roleId, bool preview, CancellationToken cancellationToken = default);
        Task<DocumentDetailDto> GetById(int documentId, int roleId);
        Task<int> Create(CreateDocumentDto entity, int userId, int roleId, string userLogin, string? userName, CancellationToken cancellationToken = default);
        Task<DocumentVersionDetailDto> CreateVersion(int documentId, CreateDocumentDto entity, int userId, int roleId, string userLogin, string? userName, CancellationToken cancellationToken = default);
        Task<int> DeleteVersion(int documentVersionId, int userId, int roleId, string userLogin, string? userName);
    }
}