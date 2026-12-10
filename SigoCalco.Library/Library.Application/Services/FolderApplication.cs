using Library.Application.Interfaces;
using Library.Domain.Interfaces;
using Library.Domain.Constants;
using Library.Domain.Models;
using Library.Domain.Dtos;
using System.Data;
using AutoMapper;

namespace Library.Application.Services
{
    public class FolderApplication : IFolderApplication
    {
        private readonly IMapper _mapper;
        private readonly IFolderRepository _folderRepository;
        private readonly IPermissionRepository _permissionRepository;
        private readonly IPermissionApplication _permissionApplication;
        private readonly IRolePermissionRepository _rolePermissionRepository;

        public FolderApplication(IMapper mapper,
            IFolderRepository folderRepository,
            IPermissionRepository permissionRepository,
            IPermissionApplication permissionApplication,
            IRolePermissionRepository rolePermissionRepository)
        {
            _mapper = mapper;
            _folderRepository = folderRepository;
            _permissionRepository = permissionRepository;
            _permissionApplication = permissionApplication;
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

                var effectivePermissions = _permissionApplication.GetEffectivePermissions(folderPath, globalPermissions, roleId);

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
        /// Método que recibe la solicitud del controlador para consultar la información detallada de una carpeta, incluyendo sus permisos específicos y roles asociados.
        /// </summary>
        /// <param name="folderId">Type: int - Identificador de la carpeta</param>
        /// <returns>Type: IEnumerable FolderDetailDto - Información solicitada</returns>
        public async Task<FolderDetailDto> GetById(int folderId)
        {
            var folderPath = await _folderRepository.GetFolderPath(folderId);

            if (folderPath is null || !folderPath.Any())
                throw new KeyNotFoundException("La carpeta no existe o no está disponible.");

            var folder = folderPath.Last();

            var permissions = (await _permissionRepository.GetAll())
                .Where(x => LibraryPermissions.All.Contains(x.permission_name))
                .OrderBy(x => x.permission_id)
                .ToList();

            var responseFolder = _mapper.Map<FolderDetailDto>(folder);

            foreach (var permission in permissions)
            {
                var folderPermission = folder.folderPermissions
                    .FirstOrDefault(x => x.permission_id == permission.permission_id);

                if (folderPermission is not null)
                {
                    var responsePermission = _mapper
                        .Map<FolderPermissionDetailDto>(folderPermission);

                    responsePermission.role_ids = responsePermission.role_ids
                        .OrderBy(x => x)
                        .ToList();

                    responseFolder.permissions.Add(responsePermission);
                }
                else
                {
                    responseFolder.permissions.Add(new FolderPermissionDetailDto
                    {
                        permission_id = permission.permission_id,
                        access_mode = "INHERIT",
                        role_ids = new List<int>()
                    });
                }
            }

            return responseFolder;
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

            var effectivePermissions = _permissionApplication.GetEffectivePermissions(folderPath, globalPermissions, roleId);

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
        /// Método que recibe la solicitud del controlador para actualizar el nombre y los permisos específicos de una carpeta.
        /// </summary>
        /// <param name="folderId">Type: int - Identificador de la carpeta</param>
        /// <param name="entity">Type: UpdateFolderDto - Información a actualizar</param>
        /// <param name="userId">Type: int - Identificador del usuario</param>
        /// <param name="roleId">Type: int - Identificador del rol</param>
        /// <param name="userLogin">Type: string - Usuario que realiza la actualización</param>
        /// <returns>Type: void - Resultado de la ejecución del proceso de actualización</returns>
        public async Task Update(int folderId, UpdateFolderDto entity, int userId, int roleId, string userLogin)
        {
            var folderPath = await _folderRepository.GetFolderPath(folderId);

            if (folderPath is null || !folderPath.Any())
                throw new KeyNotFoundException("La carpeta no existe o no está disponible.");

            var currentFolder = folderPath.Last();

            var globalPermissions = await _rolePermissionRepository.GetGlobalPermissions(roleId);

            var effectivePermissions = _permissionApplication.GetEffectivePermissions(folderPath, globalPermissions, roleId, requireViewFolder: false);

            if (!effectivePermissions.Contains(LibraryPermissions.ManageFolderPermissions))
                throw new UnauthorizedAccessException("No tiene permisos para actualizar esta carpeta.");

            var folderName = entity.folder_name.Trim();

            if (await _folderRepository.ExistsByName(currentFolder.parent_folder_id, folderName, folderId))
            {
                throw new DuplicateNameException("Ya existe una carpeta con el mismo nombre en esta ubicación.");
            }

            if (entity.permissions.Any())
            {
                var permissions = (await _permissionRepository.GetAll())
                    .Where(x => LibraryPermissions.All.Contains(x.permission_name))
                    .Select(x => x.permission_id)
                    .ToHashSet();

                if (entity.permissions.Any(x => !permissions.Contains(x.permission_id)))
                    throw new ArgumentException("Uno o varios permisos enviados no existen.");
            }

            var now = DateTime.UtcNow;

            var folder = new Folder
            {
                folder_id = folderId,
                folder_name = folderName,
                updated_by = userId,
                updated_at = now
            };

            foreach (var permission in entity.permissions)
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
                action = "Actualizar",
                module = "Biblioteca",
                description = $"Se actualizó la carpeta '{currentFolder.folder_name}' " + $"(ID: {folderId}) a '{folderName}', " + $"con {entity.permissions.Count} configuraciones de permisos.",
                user_name = userLogin,
                created_at = now
            };

            await _folderRepository.UpdateFolder(folder, log);
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para mover una carpeta a una nueva ubicación, validando su estructura jerárquica.
        /// </summary>
        /// <param name="folderId">Type: int - Identificador de la carpeta a mover</param>
        /// <param name="entity">Type: MoveFolderDto - Información del destino</param>
        /// <param name="userId">Type: int - Identificador del usuario</param>
        /// <param name="roleId">Type: int - Identificador del rol</param>
        /// <param name="userLogin">Type: string - Usuario que realiza el movimiento</param>
        /// <returns>Type: void - Resultado de la ejecución del proceso</returns>
        public async Task Move(int folderId, MoveFolderDto entity, int userId, int roleId, string userLogin)
        {
            var folderPath = await _folderRepository.GetFolderPath(folderId);

            if (folderPath is null || !folderPath.Any())
                throw new KeyNotFoundException("La carpeta que desea mover no existe o no está disponible.");

            var currentFolder = folderPath.Last();

            if (!currentFolder.parent_folder_id.HasValue)
                throw new ArgumentException("No está permitido mover la carpeta raíz de Biblioteca.");

            if (entity.parent_folder_id <= 0)
                throw new ArgumentException("Debe seleccionar una carpeta de destino válida.");

            if (folderId == entity.parent_folder_id)
                throw new ArgumentException("No puede mover una carpeta dentro de sí misma.");

            var destinationPath = await _folderRepository.GetFolderPath(entity.parent_folder_id);

            if (destinationPath is null || !destinationPath.Any())
                throw new KeyNotFoundException("La carpeta de destino no existe o no está disponible.");

            var destinationFolder = destinationPath.Last();

            if (destinationPath.Any(x => x.folder_id == folderId))
                throw new ArgumentException("No puede mover una carpeta dentro de una de sus subcarpetas.");

            if (folderPath.First().folder_id != destinationPath.First().folder_id)
                throw new ArgumentException("La carpeta de destino debe pertenecer a la misma Biblioteca.");

            var globalPermissions = await _rolePermissionRepository.GetGlobalPermissions(roleId);

            var currentPermissions = _permissionApplication.GetEffectivePermissions(folderPath, globalPermissions, roleId);

            if (!currentPermissions.Contains(LibraryPermissions.ManageFolder))
                throw new UnauthorizedAccessException("No tiene permisos para mover esta carpeta.");

            var destinationPermissions = _permissionApplication.GetEffectivePermissions(destinationPath, globalPermissions, roleId);

            if (!destinationPermissions.Contains(LibraryPermissions.ManageFolder))
                throw new UnauthorizedAccessException("No tiene permisos para mover carpetas a esta ubicación.");

            if (currentFolder.parent_folder_id == destinationFolder.folder_id)
                return;

            if (await _folderRepository.ExistsByName(destinationFolder.folder_id, currentFolder.folder_name, folderId))
            {
                throw new DuplicateNameException("Ya existe una carpeta con el mismo nombre en la ubicación de destino.");
            }

            var now = DateTime.UtcNow;

            var folder = new Folder
            {
                folder_id = folderId,
                parent_folder_id = destinationFolder.folder_id,
                updated_by = userId,
                updated_at = now
            };

            var log = new Log
            {
                action = "Mover",
                module = "Biblioteca",
                description = $"Se movió la carpeta '{currentFolder.folder_name}' " +
                              $"(ID: {folderId}) desde la carpeta " +
                              $"(ID: {currentFolder.parent_folder_id}) " +
                              $"hacia '{destinationFolder.folder_name}' " +
                              $"(ID: {destinationFolder.folder_id}).",
                user_name = userLogin,
                created_at = now
            };

            await _folderRepository.MoveFolder(folder, log);
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para enviar una carpeta, sus subcarpetas, documentos y versiones a la papelera de reciclaje.
        /// </summary>
        /// <param name="folderId">Type: int - Identificador de la carpeta a eliminar</param>
        /// <param name="userId">Type: int - Identificador del usuario</param>
        /// <param name="roleId">Type: int - Identificador del rol autenticado</param>
        /// <param name="userLogin">Type: string - Usuario que realiza la eliminación</param>
        /// <param name="userName">Type: string? - Nombre completo del usuario</param>
        /// <returns>Type: int - Identificador principal del registro en papelera</returns>
        public async Task<int> Delete(int folderId, int userId, int roleId, string userLogin, string? userName)
        {
            var folderPath = await _folderRepository.GetFolderPath(folderId);

            if (folderPath is null || !folderPath.Any())
                throw new KeyNotFoundException("La carpeta no existe o no está disponible.");

            var currentFolder = folderPath.Last();

            if (!currentFolder.parent_folder_id.HasValue)
                throw new ArgumentException("No está permitido eliminar la carpeta raíz de Biblioteca.");

            var globalPermissions = await _rolePermissionRepository.GetGlobalPermissions(roleId);

            var effectivePermissions = _permissionApplication.GetEffectivePermissions(folderPath, globalPermissions, roleId);

            if (!effectivePermissions.Contains(LibraryPermissions.ManageFolder))
                throw new UnauthorizedAccessException("No tiene permisos para eliminar esta carpeta.");

            var now = DateTime.UtcNow;

            var expiresAt = now.AddDays(30);

            var log = new Log
            {
                action = "Eliminar",
                module = "Biblioteca",
                description = $"Se envió a la papelera la carpeta '{currentFolder.folder_name}' " +
                              $"(ID: {folderId}), incluyendo todas sus subcarpetas, " +
                              $"documentos y versiones activas.",
                user_name = userLogin,
                created_at = now
            };

            var trashId = await _folderRepository.DeleteFolder(folderId, userId, userName, now, expiresAt, log);

            return trashId;
        }
    }
}