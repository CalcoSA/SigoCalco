using Library.Infrastructure.Persistance.Data;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Interfaces;
using Library.Domain.Models;
using MySqlConnector;
using System.Data;

namespace Library.Infrastructure.Persistance.Repositories
{
    public class FolderRepository : Repository<Folder>, IFolderRepository
    {
        private readonly SigoCalcoContext _context;

        public FolderRepository(SigoCalcoContext context) : base(context)
        {
            _context = context;
        }

        /// <summary>
        /// Consulta que obtiene todas las carpetas activas, incluyendo sus permisos específicos y roles asociados.
        /// </summary>
        /// <returns> Type: List Folder - Lista de carpetas con sus permisos asociados. /// </returns>
        public async Task<List<Folder>> GetAllWithPermissions()
        {
            return await _context.Set<Folder>()
                .AsNoTracking()
                .Where(x => x.deleted_at == null)
                .Include(x => x.folderPermissions)
                    .ThenInclude(x => x.permission)
                .Include(x => x.folderPermissions)
                    .ThenInclude(x => x.folderRolePermissions)
                .OrderBy(x => x.folder_id)
                .ToListAsync();
        }

        /// <summary>
        /// Consulta que obtiene la estructura jerárquica completa de una carpeta, incluyendo sus relaciones padre y la información de permisos asociados.
        /// </summary>
        /// <param name="parentFolderId">Type: int - Id de la carpeta a consultar</param>
        /// <returns>Type: List<Folder>? - Colección de carpetas que conforman la ruta jerárquica</returns>
        public async Task<List<Folder>?> GetFolderPath(int parentFolderId)
        {
            var folders = new List<Folder>();
            var visited = new HashSet<int>();

            int? currentId = parentFolderId;

            while (currentId.HasValue)
            {
                if (!visited.Add(currentId.Value))
                    throw new InvalidOperationException("Se detectó una relación circular entre carpetas.");

                var folder = await _context.Set<Folder>()
                    .AsNoTracking()
                    .Include(x => x.folderPermissions)
                        .ThenInclude(x => x.permission)
                    .Include(x => x.folderPermissions)
                        .ThenInclude(x => x.folderRolePermissions)
                    .FirstOrDefaultAsync(x => x.folder_id == currentId.Value && x.deleted_at == null);

                if (folder is null)
                    return null;

                folders.Add(folder);

                currentId = folder.parent_folder_id;
            }

            folders.Reverse();

            return folders;
        }

        /// <summary>
        /// Consulta que verifica la existencia de una carpeta con un nombre específico dentro de una carpeta padre determinada.
        /// Excluyendo opcionalmente la carpeta que se está actualizando.
        /// </summary>
        /// <param name="parentFolderId">Type: int? - Id de la carpeta padre</param>
        /// <param name="folderName">Type: string - Nombre de la carpeta a validar</param>
        /// <param name="excludeFolderId">Type: int? - Id de la carpeta a excluir de la validación</param>
        /// <returns>Type: bool - Resultado de la validación de existencia de la carpeta</returns>
        public async Task<bool> ExistsByName(int? parentFolderId, string folderName, int? excludeFolderId = null)
        {
            return await _context.Set<Folder>()
                .AsNoTracking()
                .AnyAsync(x => x.parent_folder_id == parentFolderId && x.folder_name == folderName && (!excludeFolderId.HasValue || x.folder_id != excludeFolderId.Value));
        }

        /// <summary>
        /// Método para registrar una nueva carpeta en la tabla Folder.
        /// </summary>
        /// <param name="folder">Type: Folder - Entidad de carpeta a almacenar</param>
        /// <param name="log">Type: Log - Entidad de auditoría asociada al registro</param>
        /// <returns>Type: void - Resultado de la ejecución del proceso de almacenamiento</returns>
        public async Task CreateFolder(Folder folder, Log log)
        {
            await _context.Set<Folder>().AddAsync(folder);
            await _context.Set<Log>().AddAsync(log);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
            {
                throw new DuplicateNameException("Ya existe un registro con los mismos datos.", ex);
            }
        }

        /// <summary>
        /// Método que actualiza la información de una carpeta, incluyendo su nombre, permisos específicos, roles asociados y el registro de auditoría.
        /// </summary>
        /// <param name="folder">Type: Folder - Entidad de carpeta con la información a actualizar</param>
        /// <param name="log">Type: Log - Entidad de auditoría asociada a la actualización</param>
        /// <returns>Type: void - Resultado de la ejecución del proceso de actualización</returns>
        public async Task UpdateFolder(Folder folder, Log log)
        {
            var currentFolder = await _context.Set<Folder>()
                .Include(x => x.folderPermissions)
                    .ThenInclude(x => x.folderRolePermissions)
                .FirstOrDefaultAsync(x => x.folder_id == folder.folder_id && x.deleted_at == null);

            if (currentFolder is null)
                throw new KeyNotFoundException("La carpeta no existe.");

            currentFolder.folder_name = folder.folder_name;
            currentFolder.updated_by = folder.updated_by;
            currentFolder.updated_at = folder.updated_at;

            foreach (var permission in folder.folderPermissions)
            {
                var currentPermission = currentFolder.folderPermissions
                    .FirstOrDefault(x => x.permission_id == permission.permission_id);

                if (currentPermission is null)
                {
                    currentFolder.folderPermissions.Add(permission);
                    continue;
                }

                currentPermission.access_mode = permission.access_mode;
                currentPermission.updated_by = folder.updated_by;
                currentPermission.updated_at = folder.updated_at;

                var requestedRoleIds = permission.folderRolePermissions
                    .Select(x => x.role_id)
                    .ToHashSet();

                var currentRoleIds = currentPermission.folderRolePermissions
                    .Select(x => x.role_id)
                    .ToHashSet();

                var rolesToDelete = currentPermission.folderRolePermissions
                    .Where(x => !requestedRoleIds.Contains(x.role_id))
                    .ToList();

                _context.Set<FolderRolePermission>()
                    .RemoveRange(rolesToDelete);

                foreach (var role in permission.folderRolePermissions)
                {
                    if (!currentRoleIds.Contains(role.role_id))
                    {
                        currentPermission.folderRolePermissions.Add(role);
                    }
                }
            }

            await _context.Set<Log>().AddAsync(log);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
            {
                throw new DuplicateNameException("Ya existe un registro con los mismos datos.", ex);
            }
        }

        /// <summary>
        /// Método que permite mover una carpeta a una nueva ubicación, actualizando su carpeta padre y registrando la auditoría.
        /// </summary>
        /// <param name="folder">Type: Folder - Información de la carpeta a mover</param>
        /// <param name="log">Type: Log - Entidad de auditoría asociada al movimiento</param>
        /// <returns>Type: void - Resultado de la ejecución del proceso</returns>
        public async Task MoveFolder(Folder folder, Log log)
        {
            var currentFolder = await _context.Set<Folder>()
                .FirstOrDefaultAsync(x => x.folder_id == folder.folder_id && x.deleted_at == null);

            if (currentFolder is null)
                throw new KeyNotFoundException("La carpeta no existe.");

            currentFolder.parent_folder_id = folder.parent_folder_id;
            currentFolder.updated_by = folder.updated_by;
            currentFolder.updated_at = folder.updated_at;

            await _context.Set<Log>().AddAsync(log);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
            {
                throw new DuplicateNameException("Ya existe una carpeta con el mismo nombre en la ubicación de destino.", ex);
            }
        }

        /// <summary>
        /// Método que permite enviar una carpeta, sus subcarpetas, documentos y versiones
        /// a la papelera de reciclaje, incluyendo el registro de auditoría.
        /// </summary>
        /// <param name="folderId">Type: int - Identificador de la carpeta a eliminar</param>
        /// <param name="userId">Type: int - Identificador del usuario</param>
        /// <param name="userName">Type: string? - Nombre completo del usuario</param>
        /// <param name="deletedAt">Type: DateTime - Fecha de eliminación lógica</param>
        /// <param name="expiresAt">Type: DateTime - Fecha de vencimiento en papelera</param>
        /// <param name="log">Type: Log - Entidad de auditoría asociada a la eliminación</param>
        /// <returns>Type: int - Identificador principal de la papelera</returns>
        public async Task<int> DeleteFolder(int folderId, int userId, string? userName, DateTime deletedAt, DateTime expiresAt, Log log)
        {
            var currentFolder = await _context.Set<Folder>()
                .AsTracking()
                .FirstOrDefaultAsync(x => x.folder_id == folderId && x.deleted_at == null);

            if (currentFolder is null)
                throw new KeyNotFoundException("La carpeta no existe o ya se encuentra eliminada.");

            if (!currentFolder.parent_folder_id.HasValue)
                throw new ArgumentException("No está permitido eliminar la carpeta raíz de Biblioteca.");

            var folders = new List<Folder> { currentFolder };

            var pendingFolderIds = new List<int> { folderId };

            var visited = new HashSet<int> { folderId };

            while (pendingFolderIds.Any())
            {
                var childFolders = await _context.Set<Folder>()
                    .AsTracking()
                    .Where(x => x.parent_folder_id.HasValue && pendingFolderIds.Contains(x.parent_folder_id.Value) && x.deleted_at == null)
                    .ToListAsync();

                foreach (var childFolder in childFolders)
                {
                    if (!visited.Add(childFolder.folder_id))
                        throw new InvalidOperationException("Se detectó una relación circular entre carpetas.");

                    folders.Add(childFolder);
                }

                pendingFolderIds = childFolders
                    .Select(x => x.folder_id)
                    .ToList();
            }

            var folderIds = folders
                .Select(x => x.folder_id)
                .ToList();

            var documents = await _context.Set<Document>()
                .AsTracking()
                .Include(x => x.documentVersions.Where(v => v.deleted_at == null))
                .Where(x => folderIds.Contains(x.folder_id) && x.deleted_at == null)
                .ToListAsync();

            var rootTrash = new Trash
            {
                folder_id = folderId,
                root_trash_id = null,
                document_id = null,
                expires_at = expiresAt,
                status = "TRASHED"
            };

            foreach (var folder in folders)
            {
                folder.deleted_by = userId;
                folder.deleted_by_name = userName;
                folder.deleted_at = deletedAt;

                if (folder.folder_id == folderId)
                    continue;

                rootTrash.Inverseroot_trash.Add(new Trash
                {
                    folder_id = folder.folder_id,
                    document_id = null,
                    expires_at = expiresAt,
                    status = "TRASHED"
                });
            }

            foreach (var document in documents)
            {
                document.deleted_by = userId;
                document.deleted_by_name = userName;
                document.deleted_at = deletedAt;

                foreach (var documentVersion in document.documentVersions.Where(x => x.deleted_at == null))
                {
                    documentVersion.deleted_by = userId;
                    documentVersion.deleted_by_name = userName;
                    documentVersion.deleted_at = deletedAt;
                }

                rootTrash.Inverseroot_trash.Add(new Trash
                {
                    folder_id = null,
                    document_id = document.document_id,
                    expires_at = expiresAt,
                    status = "TRASHED"
                });
            }

            await _context.Set<Trash>().AddAsync(rootTrash);

            await _context.Set<Log>().AddAsync(log);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
            {
                throw new DuplicateNameException("Uno o varios elementos ya se encuentran registrados en la papelera.", ex);
            }

            return rootTrash.trash_id;
        }
    }
}