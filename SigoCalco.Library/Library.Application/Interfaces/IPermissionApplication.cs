using Library.Domain.Dtos;
using Library.Domain.Models;

namespace Library.Application.Interfaces
{
    public interface IPermissionApplication
    {
        Task<IEnumerable<PermissionDto>> GetAll();
        HashSet<string> GetEffectivePermissions(List<Folder> folderPath, List<string> globalPermissions, int roleId, bool requireViewFolder = true);
        Task<IEnumerable<PermissionRolesDto>> GetAllWithRoles();
        Task<List<int>> UpdateRoles(int permissionId, UpdatePermissionRolesDto entity, int userId, string userLogin);
    }
}