using Library.Application.Interfaces;
using Library.Domain.Interfaces;
using Library.Domain.Constants;
using Library.Domain.Models;
using Library.Domain.Dtos;
using AutoMapper;

namespace Library.Application.Services
{
    public class PermissionApplication : IPermissionApplication
    {
        private readonly IRolePermissionRepository _rolePermissionRepository;
        private readonly IPermissionRepository _permissionRepository;
        private readonly IMapper _mapper;

        public PermissionApplication(IRolePermissionRepository rolePermissionRepository,
            IPermissionRepository permissionRepository,
            IMapper mapper)
        {
            _rolePermissionRepository = rolePermissionRepository;
            _permissionRepository = permissionRepository;
            _mapper = mapper;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para obtener todos los Permisos.
        /// </summary>
        /// <returns>Type: IEnumerable<PermissionDto> - Lista con la información solicitada</returns>
        public async Task<IEnumerable<PermissionDto>> GetAll()
        {
            var permissions = await _permissionRepository.GetAll();
            var responsePermission = _mapper.Map<IEnumerable<PermissionDto>>(permissions.OrderBy(x => x.permission_id));

            return responsePermission;
        }

        /// <summary>
        /// Calcula los permisos efectivos de un rol sobre una ruta de carpetas,
        /// combinando los permisos globales del rol con los permisos específicos
        /// configurados en cada nivel de la jerarquía.
        /// </summary>
        /// <param name="folderPath">Type: List Folder - Ruta jerárquica desde la raíz hasta la carpeta objetivo</param>
        /// <param name="globalPermissions">Type: List string - Permisos globales asignados al rol</param>
        /// <param name="roleId">Type: int - Identificador del rol autenticado</param>
        /// <param name="requireViewFolder">Type: bool - Indica si se exige el permiso de visualización</param>
        /// <returns>Type: HashSet string - Permisos efectivos del rol</returns>
        public HashSet<string> GetEffectivePermissions(List<Folder> folderPath, List<string> globalPermissions, int roleId, bool requireViewFolder = true)
        {
            var localPermissions = new HashSet<string>();
            var effectivePermissions = new HashSet<string>();

            foreach (var folder in folderPath)
            {
                foreach (var permission in folder.folderPermissions)
                {
                    var permissionName = permission.permission.permission_name;

                    switch (permission.access_mode)
                    {
                        case "INHERIT":
                            break;

                        case "ALL":
                            localPermissions.Add(permissionName);
                            break;

                        case "SELECTED":
                            if (permission.folderRolePermissions
                                .Any(x => x.role_id == roleId))
                            {
                                localPermissions.Add(permissionName);
                            }
                            else
                            {
                                localPermissions.Remove(permissionName);
                            }
                            break;

                        case "NONE":
                        default:
                            localPermissions.Remove(permissionName);
                            break;
                    }
                }

                effectivePermissions = new HashSet<string>(globalPermissions);
                effectivePermissions.UnionWith(localPermissions);

                if (effectivePermissions.Contains(LibraryPermissions.ManageFolder))
                    effectivePermissions.Add(LibraryPermissions.ViewFolder);

                if (effectivePermissions.Contains(LibraryPermissions.ManageDocument))
                    effectivePermissions.Add(LibraryPermissions.ViewDocument);

                if (requireViewFolder &&
                    !effectivePermissions.Contains(LibraryPermissions.ViewFolder))
                {
                    return new HashSet<string>();
                }
            }

            return effectivePermissions;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para consultar todos los permisos globales registrados, incluyendo los identificadores de los roles que tienen asignado cada permiso.
        /// </summary>
        /// <returns>Type: IEnumerable PermissionRolesDto - Lista de permisos globales con sus roles asociados</returns>
        public async Task<IEnumerable<PermissionRolesDto>> GetAllWithRoles()
        {
            var permissions = await _permissionRepository.GetAllWithRoles();
            var responsePermissions = _mapper.Map<IEnumerable<PermissionRolesDto>>(permissions);

            return responsePermissions;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para actualizar los roles asociados a un permiso global, validando la información recibida y preparando el registro de auditoría de la operación.
        /// </summary>
        /// <param name="permissionId">Type: int - Identificador del permiso global a configurar</param>
        /// <param name="entity">Type: UpdatePermissionRolesDto - Información de los roles que deben quedar asociados al permiso</param>
        /// <param name="userId">Type: int - Identificador del usuario que realiza la actualización</param>
        /// <param name="userLogin">Type: string - Usuario que realiza la actualización</param>
        /// <returns>Type: List int - Lista de identificadores de los roles asignados al permiso</returns>
        public async Task<List<int>> UpdateRoles(int permissionId, UpdatePermissionRolesDto entity, int userId, string userLogin)
        {
            if (permissionId <= 0)
                throw new ArgumentException("El identificador del permiso no es válido.");

            if (entity.role_ids is null)
                throw new ArgumentException("Debe enviar la lista de roles asociados al permiso.");

            if (entity.role_ids.Any(x => x <= 0))
                throw new ArgumentException("Uno o varios identificadores de roles no son válidos.");

            var roleIds = entity.role_ids
                .Distinct()
                .OrderBy(x => x)
                .ToList();

            var log = new Log
            {
                action = "Actualizar permisos",
                module = "Biblioteca",
                description = $"Se actualizaron los roles asociados al permiso (ID: {permissionId}).",
                user_name = userLogin,
                created_at = DateTime.UtcNow
            };

            await _rolePermissionRepository.UpdateRoles(permissionId, roleIds, userId, log);

            return roleIds;
        }
    }
}