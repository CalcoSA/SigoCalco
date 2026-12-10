using Library.Domain.Models;

namespace Library.Domain.Interfaces
{
    public interface IFolderRepository : IRepository<Folder>
    {
        Task<List<Folder>> GetAllWithPermissions();
        Task<List<Folder>?> GetFolderPath(int parentFolderId);
        Task<bool> ExistsByName(int? parentFolderId, string folderName, int? excludeFolderId = null);
        Task CreateFolder(Folder folder, Log log);
        Task UpdateFolder(Folder folder, Log log);
        Task MoveFolder(Folder folder, Log log);
        Task<int> DeleteFolder(int folderId, int userId, string? userName, DateTime deletedAt, DateTime expiresAt, Log log);
    }
}