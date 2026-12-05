using Library.Domain.Dtos;

namespace Library.Application.Interfaces
{
    public interface IPermissionApplication
    {
        Task<IEnumerable<PermissionDto>> GetAll();
    }
}