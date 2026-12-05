using Library.Domain.Dtos;

namespace Library.Application.Interfaces
{
    public interface IFolderApplication
    {
        Task<IEnumerable<FolderDto>> GetAll(int roleId);
        Task<int> Create(CreateFolderDto entity, int userId, int roleId, string userLogin);
    }
}