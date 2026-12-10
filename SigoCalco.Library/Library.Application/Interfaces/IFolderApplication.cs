using Library.Domain.Dtos;

namespace Library.Application.Interfaces
{
    public interface IFolderApplication
    {
        Task<IEnumerable<FolderDto>> GetAll(int roleId);
        Task<FolderDetailDto> GetById(int folderId);
        Task<int> Create(CreateFolderDto entity, int userId, int roleId, string userLogin);
        Task Update(int folderId, UpdateFolderDto entity, int userId, int roleId, string userLogin);
        Task Move(int folderId, MoveFolderDto entity, int userId, int roleId, string userLogin);
        Task<int> Delete(int folderId, int userId, int roleId, string userLogin, string? userName);
    }
}