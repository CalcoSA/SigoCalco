using Library.Domain.Interfaces;
using Library.Domain.Models;
using Library.Infrastructure.Persistance.Data;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using System.Data;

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

        /// <summary>
        /// Método que actualiza las relaciones entre un permiso global y los roles asignados.
        /// </summary>
        /// <param name="permissionId">Type: int - Identificador del permiso global</param>
        /// <param name="roleIds">Type: List int - Identificadores de los roles que deben quedar asociados al permiso</param>
        /// <param name="userId">Type: int - Identificador del usuario que realiza la actualización</param>
        /// <param name="log">Type: Log - Información de auditoría asociada a la actualización</param>
        /// <returns>Type: Task - Resultado de la ejecución del proceso de actualización</returns>
        public async Task UpdateRoles(int permissionId, List<int> roleIds, int userId, Log log)
        {
            await using var transaction = await _context.Database
                .BeginTransactionAsync(IsolationLevel.Serializable);

            var permission = await _context.Set<Permission>()
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.permission_id == permissionId);

            if (permission is null)
                throw new KeyNotFoundException("El permiso solicitado no existe.");

            var currentRoles = await _context.Set<RolePermission>()
                .AsTracking()
                .Where(x => x.permission_id == permissionId)
                .ToListAsync();

            var requestedRoleIds = roleIds.ToHashSet();

            var currentRoleIds = currentRoles
                .Select(x => x.role_id)
                .ToHashSet();

            var rolesToDelete = currentRoles
                .Where(x => !requestedRoleIds.Contains(x.role_id))
                .ToList();

            var rolesToAdd = requestedRoleIds
                .Where(x => !currentRoleIds.Contains(x))
                .OrderBy(x => x)
                .Select(x => new RolePermission
                {
                    role_id = x,
                    permission_id = permissionId,
                    created_by = userId,
                    created_at = log.created_at
                })
                .ToList();

            if (!rolesToDelete.Any() && !rolesToAdd.Any())
            {
                await transaction.CommitAsync();

                return;
            }

            if (rolesToDelete.Any())
            {
                _context.Set<RolePermission>().RemoveRange(rolesToDelete);
            }

            if (rolesToAdd.Any())
            {
                await _context.Set<RolePermission>().AddRangeAsync(rolesToAdd);
            }

            foreach (var role in rolesToDelete)
            {
                await _context.Set<Log>().AddAsync(new Log
                {
                    action = "Retirar permiso",
                    module = log.module,
                    description = $"Se retiró el permiso global " +
                                  $"'{permission.permission_name}' " +
                                  $"(ID: {permissionId}) " +
                                  $"del rol (ID: {role.role_id}).",
                    user_name = log.user_name,
                    created_at = log.created_at
                });
            }

            foreach (var role in rolesToAdd)
            {
                await _context.Set<Log>().AddAsync(new Log
                {
                    action = "Asignar permiso",
                    module = log.module,
                    description = $"Se asignó el permiso global " +
                                  $"'{permission.permission_name}' " +
                                  $"(ID: {permissionId}) " +
                                  $"al rol (ID: {role.role_id}).",
                    user_name = log.user_name,
                    created_at = log.created_at
                });
            }

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
            {
                throw new DuplicateNameException("Uno o varios roles ya tienen asignado el permiso solicitado.", ex);
            }

            await transaction.CommitAsync();
        }
    }
}