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
        /// </summary>
        /// <param name="parentFolderId">Type: int - Id de la carpeta padre</param>
        /// <param name="folderName">Type: string - Nombre de la carpeta a validar</param>
        /// <returns>Type: bool - Resultado de la validación de existencia de la carpeta</returns>
        public async Task<bool> ExistsByName(int parentFolderId, string folderName)
        {
            return await _context.Set<Folder>()
                .AsNoTracking()
                .AnyAsync(x => x.parent_folder_id == parentFolderId && x.folder_name == folderName);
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
    }
}