using Library.Domain.Models;

namespace Library.Domain.Interfaces
{
    public interface IPermissionRepository : IRepository<Permission>
    {
        Task<List<Permission>> GetAllWithRoles();
    }
}