using Library.Infrastructure.Persistance.Data;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Interfaces;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Repositories
{
    public class PermissionRepository : Repository<Permission>, IPermissionRepository
    {
        private readonly SigoCalcoContext _context;

        public PermissionRepository(SigoCalcoContext context) : base(context)
        {
            _context = context;
        }

        /// <summary>
        /// Consulta que obtiene todos los permisos globales registrados, incluyendo las relaciones con los roles que tienen asignado cada permiso.
        /// </summary>
        /// <returns>Type: List Permission - Lista de permisos con sus roles asociados</returns>
        public async Task<List<Permission>> GetAllWithRoles()
        {
            return await _context.Set<Permission>()
                .AsNoTracking()
                .Include(x => x.rolePermissions)
                .OrderBy(x => x.permission_id)
                .ToListAsync();
        }
    }
}