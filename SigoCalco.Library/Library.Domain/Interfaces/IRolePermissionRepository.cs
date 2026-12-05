using Library.Domain.Models;

namespace Library.Domain.Interfaces
{
    public interface IRolePermissionRepository : IRepository<RolePermission>
    {
        Task<List<string>> GetGlobalPermissions(int roleId);
    }
}