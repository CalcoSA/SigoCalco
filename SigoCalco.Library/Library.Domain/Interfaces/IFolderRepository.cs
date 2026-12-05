using Library.Domain.Models;

namespace Library.Domain.Interfaces
{
    public interface IFolderRepository : IRepository<Folder>
    {
        Task<List<Folder>> GetAllWithPermissions();
        Task<List<Folder>?> GetFolderPath(int parentFolderId);
        Task<bool> ExistsByName(int parentFolderId, string folderName);
        Task CreateFolder(Folder folder, Log log);
    }
}