using Library.Application.Interfaces;
using Library.Domain.Interfaces;
using Library.Domain.Constants;
using Library.Domain.Models;
using Library.Domain.Dtos;
using System.Data;

namespace Library.Application.Services
{
    public class FolderApplication : IFolderApplication
    {
        private readonly IFolderRepository _folderRepository;
        private readonly IPermissionRepository _permissionRepository;
        private readonly IRolePermissionRepository _rolePermissionRepository;

        public FolderApplication(IFolderRepository folderRepository,
            IPermissionRepository permissionRepository,
            IRolePermissionRepository rolePermissionRepository)
        {
            _folderRepository = folderRepository;
            _permissionRepository = permissionRepository;
            _rolePermissionRepository = rolePermissionRepository;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para consultar todas las carpetas autorizadas para el rol autenticado.
        /// </summary>
        /// <param name="roleId"> Type: int - Identificador del rol autenticado. /// </param>
        /// <returns> Type: IEnumerable - Lista de carpetas con sus permisos efectivos. </returns>
        public async Task<IEnumerable<FolderDto>> GetAll(int roleId)
        {
            var folders = await _folderRepository.GetAllWithPermissions();

            var globalPermissions = await _rolePermissionRepository.GetGlobalPermissions(roleId);

            var foldersById = folders.ToDictionary(x => x.folder_id);

            var responseFolders = new List<FolderDto>();

            foreach (var folder in folders)
            {
                var folderPath = new List<Folder>();

                var visited = new HashSet<int>();

                var currentFolder = folder;

                while (true)
                {
                    if (!visited.Add(currentFolder.folder_id))
                    {
                        folderPath.Clear();
                        break;
                    }

                    folderPath.Add(currentFolder);

                    if (!currentFolder.parent_folder_id.HasValue)
                        break;

                    if (!foldersById.TryGetValue(currentFolder.parent_folder_id.Value, out var parentFolder))
                    {
                        folderPath.Clear();
                        break;
                    }

                    currentFolder = parentFolder;
                }

                if (!folderPath.Any())
                    continue;

                folderPath.Reverse();

                var effectivePermissions = GetEffectivePermissions(folderPath, globalPermissions, roleId);

                if (!effectivePermissions.Contains(LibraryPermissions.ViewFolder))
                    continue;

                responseFolders.Add(new FolderDto
                {
                    folder_id = folder.folder_id,
                    folder_uuid = folder.folder_uuid,
                    parent_folder_id = folder.parent_folder_id,
                    folder_name = folder.folder_name,
                    created_by = folder.created_by,
                    created_at = folder.created_at,
                    updated_by = folder.updated_by,
                    updated_at = folder.updated_at,
                    effective_permissions = LibraryPermissions.All
                        .Where(x => effectivePermissions.Contains(x))
                        .ToList()
                });
            }

            return responseFolders;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para crear una carpeta o subcarpeta validando los permisos globales y específicos del rol autenticado.
        /// </summary>
        /// <param name="entity">Type: CreateFolderDto - Entidad con la infromación para crear</param>
        /// <param name="userId">Type: int - Identificador del usuario creador</param>
        /// <param name="roleId">Type: int - Identificador del IdRole creador</param>
        /// <param name="userLogin">Type: string - Usuario creador</param>
        /// <returns>Type: RoleDetailDto - Rol con sus opciones de menú asociadas</returns>
        public async Task<int> Create(CreateFolderDto entity, int userId, int roleId, string userLogin)
        {
            var folderPath = await _folderRepository.GetFolderPath(entity.parent_folder_id);

            if (folderPath is null || !folderPath.Any())
                throw new KeyNotFoundException("La carpeta padre no existe o no está disponible.");

            var parentFolder = folderPath.Last();

            var globalPermissions = await _rolePermissionRepository.GetGlobalPermissions(roleId);

            var effectivePermissions = GetEffectivePermissions(folderPath, globalPermissions, roleId);

            if (!effectivePermissions.Contains(LibraryPermissions.ManageFolder))
                throw new UnauthorizedAccessException("No tiene permisos para crear carpetas en esta ubicación.");

            var customPermissions = entity.permissions
                .Where(x => x.access_mode != "INHERIT")
                .ToList();

            if (customPermissions.Any() && !effectivePermissions.Contains(LibraryPermissions.ManageFolderPermissions))
                throw new UnauthorizedAccessException("No tiene autorización para configurar permisos de carpeta.");

            if (entity.permissions.Any())
            {
                var permissions = (await _permissionRepository.GetAll())
                    .Where(x => LibraryPermissions.All.Contains(x.permission_name))
                    .Select(x => x.permission_id)
                    .ToHashSet();

                if (entity.permissions.Any(x => !permissions.Contains(x.permission_id)))
                    throw new ArgumentException("Uno o varios permisos enviados no existen.");
            }

            var folderName = entity.folder_name.Trim();

            if (await _folderRepository.ExistsByName(parentFolder.folder_id, folderName))
                throw new DuplicateNameException("Ya existe una carpeta con el mismo nombre en esta ubicación.");

            var now = DateTime.UtcNow;

            var folder = new Folder
            {
                folder_uuid = Guid.NewGuid(),
                parent_folder_id = parentFolder.folder_id,
                folder_name = folderName,
                created_by = userId,
                created_at = now
            };

            foreach (var permission in customPermissions)
            {
                var folderPermission = new FolderPermission
                {
                    permission_id = permission.permission_id,
                    access_mode = permission.access_mode,
                    created_by = userId,
                    created_at = now
                };

                if (permission.access_mode == "SELECTED")
                {
                    foreach (var selectedRoleId in permission.role_ids)
                    {
                        folderPermission.folderRolePermissions.Add(
                            new FolderRolePermission
                            {
                                role_id = selectedRoleId,
                                created_by = userId,
                                created_at = now
                            });
                    }
                }

                folder.folderPermissions.Add(folderPermission);
            }

            var log = new Log
            {
                action = "Crear",
                module = "Biblioteca",
                description = $"Se creó la carpeta '{folderName}' " + $"dentro de '{parentFolder.folder_name}' " + $"con {customPermissions.Count} permisos personalizados.",
                user_name = userLogin,
                created_at = now
            };

            await _folderRepository.CreateFolder(folder, log);

            return folder.folder_id;
        }

        /// <summary>
        /// Calcula los permisos efectivos de un rol sobre una ruta de carpetas,
        /// combinando los permisos globales del rol con los permisos específicos
        /// configurados en cada nivel de la jerarquía.
        /// </summary>
        /// <param name="folderPath">Type: List<Folder> - Lista de carpetas que conforman la ruta jerárquica desde la raíz hasta la carpeta objetivo</param>
        /// <param name="globalPermissions">Type: List<string> - Lista de permisos globales asignados al rol</param>
        /// <param name="roleId">Type: int - Identificador del rol para el cual se calcularán los permisos efectivos</param>
        /// <returns>Type: HashSet<string> - Colección de permisos efectivos resultantes de aplicar las reglas de herencia y restricciones de la ruta de carpetas</returns>
        private static HashSet<string> GetEffectivePermissions(List<Folder> folderPath, List<string> globalPermissions, int roleId)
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

                if (!effectivePermissions.Contains(LibraryPermissions.ViewFolder))
                    return new HashSet<string>();
            }

            return effectivePermissions;
        }
    }
}