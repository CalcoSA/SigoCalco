using Library.Infrastructure.Persistance.Data;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Interfaces;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Repositories
{
    public class RolePermissionRepository : Repository<RolePermission>, IRolePermissionRepository
    {
        private readonly SigoCalcoContext _context;

        public RolePermissionRepository(SigoCalcoContext context) : base(context)
        {
            _context = context;
        }

        /// <summary>
        /// Consulta que obtiene los permisos globales asignados a un rol.
        /// </summary>
        /// <param name="roleId">Type: int - Id del rol a buscar</param>
        /// <returns>Type: string - Lista con la infromación solicitada</returns>
        public async Task<List<string>> GetGlobalPermissions(int roleId)
        {
            return await _context.Set<RolePermission>()
                .AsNoTracking()
                .Where(x => x.role_id == roleId)
                .Select(x => x.permission.permission_name)
                .ToListAsync();
        }
    }
}