using Library.Infrastructure.Persistance.Data;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Interfaces;
using Library.Domain.Models;
using System.Data;

namespace Library.Infrastructure.Persistance.Repositories
{
    public class TrashRepository : Repository<Trash>, ITrashRepository
    {
        private readonly SigoCalcoContext _context;

        public TrashRepository(SigoCalcoContext context) : base(context)
        {
            _context = context;
        }

        /// <summary>
        /// Consulta que obtiene las versiones de un documento que se encuentran en la papelera y cuyo periodo de retención aún no ha vencido.
        /// </summary>
        /// <param name="documentId">Type: int - Identificador del documento</param>
        /// <returns>Type: List Trash - Lista de versiones en papelera</returns>
        public async Task<List<Trash>> GetTrashedVersions(int documentId)
        {
            var now = DateTime.UtcNow;

            return await _context.Set<Trash>()
                .AsNoTracking()
                .Include(x => x.documentVersion)
                .Where(x =>
                    x.document_version_id != null &&
                    x.documentVersion != null &&
                    x.documentVersion.document_id == documentId &&
                    x.documentVersion.document.deleted_at == null &&
                    x.documentVersion.deleted_at != null &&
                    x.status == "TRASHED" &&
                    x.expires_at > now)
                .OrderByDescending(x => x.documentVersion!.version_number)
                .ToListAsync();
        }

        /// <summary>
        /// Consulta que obtiene de manera paginada los elementos principales de la papelera, incluyendo sus elementos secundarios y versiones asociadas a una misma operación de eliminación.
        /// </summary>
        /// <param name="page">Type: int - Número de página</param>
        /// <param name="take">Type: int - Cantidad de registros por página</param>
        /// <returns>Elementos principales, secundarios, versiones y total de registros</returns>
        public async Task<(List<Trash> Items, List<Trash> Children, List<DocumentVersion> Versions, int Total)> GetAll(int page, int take)
        {
            var now = DateTime.UtcNow;

            var query = _context.Set<Trash>()
                .AsNoTracking()
                .Where(x =>
                    x.status == "TRASHED" &&
                    x.expires_at > now &&
                    (
                        (x.folder != null && x.folder.deleted_at != null) ||
                        (x.document != null && x.document.deleted_at != null) ||
                        (x.documentVersion != null && x.documentVersion.deleted_at != null)
                    ));

            var rootQuery = query.Where(x => x.root_trash_id == null);

            var total = await rootQuery.CountAsync();

            var skip = ((long)page - 1) * take;

            if (skip >= total)
            {
                return (new List<Trash>(), new List<Trash>(), new List<DocumentVersion>(), total);
            }

            var items = await IncludeDetails(rootQuery)
                .OrderByDescending(x => x.trash_id)
                .Skip((int)skip)
                .Take(take)
                .ToListAsync();

            var rootIds = items
                .Select(x => x.trash_id)
                .ToList();

            var children = await IncludeDetails(query)
                .Where(x => x.root_trash_id.HasValue && rootIds.Contains(x.root_trash_id.Value))
                .ToListAsync();

            var documentIds = items
                .Concat(children)
                .Where(x => x.document_id.HasValue)
                .Select(x => x.document_id!.Value)
                .Distinct()
                .ToList();

            var versions = new List<DocumentVersion>();

            if (documentIds.Any())
            {
                versions = await _context.Set<DocumentVersion>()
                    .AsNoTracking()
                    .Include(x => x.document)
                        .ThenInclude(x => x.folder)
                    .Where(x =>
                        documentIds.Contains(x.document_id) &&
                        x.deleted_at != null &&
                        x.deleted_at == x.document.deleted_at &&
                        !_context.Set<Trash>().Any(t => t.document_version_id == x.document_version_id))
                    .OrderByDescending(x => x.version_number)
                    .ToListAsync();
            }

            return (items, children, versions, total);
        }

        /// <summary>
        /// Método que incluye las relaciones necesarias para consultar la información detallada de los elementos en papelera.
        /// </summary>
        /// <param name="query">Type: IQueryable Trash - Consulta de papelera</param>
        /// <returns>Type: IQueryable Trash - Consulta con sus relaciones</returns>
        private static IQueryable<Trash> IncludeDetails(IQueryable<Trash> query)
        {
            return query
                .Include(x => x.folder)
                    .ThenInclude(x => x!.parent_folder)
                .Include(x => x.document)
                    .ThenInclude(x => x!.folder)
                .Include(x => x.documentVersion)
                    .ThenInclude(x => x!.document)
                        .ThenInclude(x => x.folder);
        }

        /// <summary>
        /// Método que permite restaurar un elemento de la papelera, incluyendo sus descendientes y las entidades necesarias para recuperar su ubicación dentro de Biblioteca.
        /// </summary>
        /// <param name="trashId">Type: int - Identificador del registro de papelera</param>
        /// <param name="documentVersionId">Type: int? - Identificador opcional de la versión</param>
        /// <param name="log">Type: Log - Entidad de auditoría asociada</param>
        public async Task Restore(int trashId, int? documentVersionId, Log log)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            var now = DateTime.UtcNow;

            var trashSet = _context.Set<Trash>();

            var selectedTrash = await trashSet
                .AsTracking()
                .FirstOrDefaultAsync(x => x.trash_id == trashId);

            if (selectedTrash is null)
                throw new KeyNotFoundException("El elemento no existe en la papelera.");

            ValidateRestorable(selectedTrash, now);

            var groups = new Dictionary<int, List<Trash>>();
            var trashIdsToRemove = new HashSet<int>();
            var foldersToRestore = new Dictionary<int, Folder>();
            var documentsToRestore = new Dictionary<int, (Document Document, Trash Trash)>();
            var versionsToRestore = new Dictionary<int, DocumentVersion>();
            var validatedFolderPaths = new HashSet<int>();

            async Task<List<Trash>> LoadGroup(Trash trash)
            {
                var rootId = trash.root_trash_id ?? trash.trash_id;

                if (groups.TryGetValue(rootId, out var existingGroup))
                    return existingGroup;

                var group = await trashSet
                    .AsTracking()
                    .Include(x => x.folder)
                    .Include(x => x.document)
                    .Include(x => x.documentVersion)
                    .Where(x => x.trash_id == rootId || x.root_trash_id == rootId)
                    .ToListAsync();

                var root = group.FirstOrDefault(x => x.trash_id == rootId && x.root_trash_id == null);

                if (root is null)
                    throw new InvalidOperationException("No se encontró el registro principal de la papelera.");

                foreach (var item in group)
                    ValidateRestorable(item, now);

                groups.Add(rootId, group);

                return group;
            }

            async Task MarkTrashForRemoval(Trash trash)
            {
                await LoadGroup(trash);

                trashIdsToRemove.Add(trash.trash_id);
            }

            async Task RestoreFolderPath(int? folderId)
            {
                var visited = new HashSet<int>();

                while (folderId.HasValue)
                {
                    if (!visited.Add(folderId.Value))
                        throw new InvalidOperationException("Se detectó una relación circular entre carpetas.");

                    if (validatedFolderPaths.Contains(folderId.Value))
                        break;

                    var folder = await _context.Set<Folder>().FindAsync(folderId.Value);

                    if (folder is null)
                        throw new KeyNotFoundException("La carpeta original del elemento no existe.");

                    if (folder.deleted_at != null)
                    {
                        var folderTrash = await trashSet
                            .AsTracking()
                            .FirstOrDefaultAsync(x => x.folder_id == folder.folder_id);

                        if (folderTrash is null)
                            throw new InvalidOperationException("No se encontró la carpeta eliminada en la papelera.");

                        await MarkTrashForRemoval(folderTrash);

                        foldersToRestore[folder.folder_id] = folder;
                    }

                    folderId = folder.parent_folder_id;
                }

                validatedFolderPaths.UnionWith(visited);
            }

            async Task<List<DocumentVersion>> GetAssociatedVersions(Document document)
            {
                return await _context.Set<DocumentVersion>()
                    .AsTracking()
                    .Where(x =>
                        x.document_id == document.document_id &&
                        x.deleted_at != null &&
                        x.deleted_at == document.deleted_at &&
                        !trashSet.Any(t => t.document_version_id == x.document_version_id))
                    .ToListAsync();
            }

            async Task RestoreDocument(Document document, bool includeVersions)
            {
                await RestoreFolderPath(document.folder_id);

                if (document.deleted_at == null)
                {
                    if (includeVersions)
                        throw new InvalidOperationException("El documento seleccionado ya se encuentra activo.");

                    return;
                }

                var documentTrash = await trashSet
                    .AsTracking()
                    .FirstOrDefaultAsync(x => x.document_id == document.document_id);

                if (documentTrash is null)
                    throw new InvalidOperationException("No se encontró el documento eliminado en la papelera.");

                await MarkTrashForRemoval(documentTrash);

                documentsToRestore[document.document_id] = (document, documentTrash);

                if (includeVersions)
                {
                    var documentVersions = await GetAssociatedVersions(document);

                    foreach (var version in documentVersions)
                    {
                        versionsToRestore[version.document_version_id] = version;
                    }
                }
            }

            async Task RestoreVersion(DocumentVersion version)
            {
                if (version.deleted_at == null)
                    throw new InvalidOperationException("La versión seleccionada ya se encuentra activa.");

                var document = await _context.Set<Document>().FindAsync(version.document_id);

                if (document is null)
                    throw new KeyNotFoundException("El documento asociado a la versión no existe.");

                await RestoreDocument(document, false);

                versionsToRestore[version.document_version_id] = version;
            }

            var selectedGroup = await LoadGroup(selectedTrash);

            if (documentVersionId.HasValue)
            {
                if (!selectedTrash.document_id.HasValue)
                    throw new ArgumentException("El registro seleccionado no corresponde a un documento.");

                var document = selectedTrash.document!;

                var version = await _context.Set<DocumentVersion>().FindAsync(documentVersionId.Value);

                if (version is null || version.document_id != document.document_id)
                {
                    throw new KeyNotFoundException("La versión no pertenece al documento seleccionado.");
                }

                var hasIndependentTrash = await trashSet.AnyAsync(x => x.document_version_id == version.document_version_id);

                if (hasIndependentTrash)
                    throw new ArgumentException("La versión tiene un registro independiente en la papelera.");

                if (document.deleted_at == null || version.deleted_at == null || version.deleted_at != document.deleted_at)
                {
                    throw new InvalidOperationException("La versión no pertenece a la operación de eliminación del documento.");
                }

                await RestoreVersion(version);
            }

            else if (selectedTrash.documentVersion is not null)
            {
                await RestoreVersion(selectedTrash.documentVersion);
                await MarkTrashForRemoval(selectedTrash);
            }

            else if (selectedTrash.document is not null)
            {
                await RestoreDocument(selectedTrash.document, true);
            }

            else if (selectedTrash.folder is not null)
            {
                var foldersByParent = selectedGroup
                    .Where(x => x.folder is not null)
                    .ToLookup(x => x.folder!.parent_folder_id);

                var documentsByFolder = selectedGroup
                    .Where(x => x.document is not null)
                    .ToLookup(x => x.document!.folder_id);

                var pendingFolders = new Queue<Trash>();
                var visitedFolders = new HashSet<int>();

                pendingFolders.Enqueue(selectedTrash);

                while (pendingFolders.Count > 0)
                {
                    var folderTrash = pendingFolders.Dequeue();
                    var folder = folderTrash.folder!;

                    if (!visitedFolders.Add(folder.folder_id))
                        throw new InvalidOperationException("Se detectó una relación circular entre carpetas.");

                    if (folder.deleted_at == null)
                        throw new InvalidOperationException("Una de las carpetas seleccionadas ya se encuentra activa.");

                    await RestoreFolderPath(folder.folder_id);

                    foreach (var documentTrash in documentsByFolder[folder.folder_id])
                    {
                        await RestoreDocument(documentTrash.document!, true);
                    }

                    foreach (var childFolder in foldersByParent[folder.folder_id])
                    {
                        pendingFolders.Enqueue(childFolder);
                    }
                }
            }
            else
            {
                throw new InvalidOperationException("El registro de papelera no contiene un elemento válido.");
            }

            foreach (var item in documentsToRestore.Values)
            {
                var associatedVersions = await GetAssociatedVersions(item.Document);
                var hasActiveVersion = await _context.Set<DocumentVersion>().AnyAsync(x => x.document_id == item.Document.document_id && x.deleted_at == null);
                var hasRestoredVersion = versionsToRestore.Values.Any(x => x.document_id == item.Document.document_id);

                if (!hasActiveVersion && !hasRestoredVersion)
                    throw new InvalidOperationException("No hay versiones disponibles para recuperar el documento.");

                foreach (var version in associatedVersions)
                {
                    if (versionsToRestore.ContainsKey(version.document_version_id))
                        continue;

                    await trashSet.AddAsync(new Trash
                    {
                        root_trash_id = null,
                        folder_id = null,
                        document_id = null,
                        document_version_id = version.document_version_id,
                        expires_at = item.Trash.expires_at,
                        status = "TRASHED"
                    });
                }
            }

            foreach (var group in groups.Values)
            {
                var remainingItems = group
                    .Where(x => !trashIdsToRemove.Contains(x.trash_id))
                    .ToList();

                ReorganizeTrashGroup(remainingItems);
            }

            foreach (var folder in foldersToRestore.Values)
            {
                folder.deleted_by = null;
                folder.deleted_by_name = null;
                folder.deleted_at = null;
            }

            foreach (var item in documentsToRestore.Values)
            {
                item.Document.deleted_by = null;
                item.Document.deleted_by_name = null;
                item.Document.deleted_at = null;
            }

            foreach (var version in versionsToRestore.Values)
            {
                version.deleted_by = null;
                version.deleted_by_name = null;
                version.deleted_at = null;
            }

            log.description =
                $"Se restauró el elemento de papelera (ID: {trashId}). " +
                $"Carpetas: {foldersToRestore.Count}, " +
                $"documentos: {documentsToRestore.Count}, " +
                $"versiones: {versionsToRestore.Count}.";

            await _context.Set<Log>().AddAsync(log);

            var trashToRemove = groups.Values
                .SelectMany(x => x)
                .Where(x => trashIdsToRemove.Contains(x.trash_id))
                .ToList();

            await _context.SaveChangesAsync();

            var childTrash = trashToRemove
                .Where(x => x.root_trash_id.HasValue)
                .ToList();

            if (childTrash.Any())
            {
                trashSet.RemoveRange(childTrash);

                await _context.SaveChangesAsync();
            }

            var rootTrash = trashToRemove
                .Where(x => !x.root_trash_id.HasValue)
                .ToList();

            if (rootTrash.Any())
            {
                trashSet.RemoveRange(rootTrash);

                await _context.SaveChangesAsync();
            }

            await transaction.CommitAsync();
        }

        /// <summary>
        /// Método que valida si un registro de papelera se encuentra disponible para su restauración.
        /// </summary>
        /// <param name="trash">Type: Trash - Registro de papelera</param>
        /// <param name="now">Type: DateTime - Fecha actual en UTC</param>
        private static void ValidateRestorable(Trash trash, DateTime now)
        {
            if (trash.status != "TRASHED")
                throw new InvalidOperationException("El elemento no se encuentra disponible para restauración.");

            if (trash.expires_at <= now)
                throw new InvalidOperationException("El periodo de retención del elemento en la papelera ha vencido.");
        }

        /// <summary>
        /// Método que reorganiza los registros que permanecen en la papelera después de una restauración parcial.
        /// </summary>
        /// <param name="remainingItems">Type: List Trash - Elementos que permanecen en papelera</param>
        private static void ReorganizeTrashGroup(List<Trash> remainingItems)
        {
            var foldersById = remainingItems
                .Where(x => x.folder is not null)
                .ToDictionary(x => x.folder!.folder_id);

            foreach (var item in remainingItems)
            {
                var root = item;

                var visited = new HashSet<int>
                {
                    item.trash_id
                };

                int? parentFolderId = item.folder is not null
                    ? item.folder.parent_folder_id
                    : item.document?.folder_id;

                while (parentFolderId.HasValue && foldersById.TryGetValue(parentFolderId.Value, out var parent))
                {
                    if (!visited.Add(parent.trash_id))
                        throw new InvalidOperationException("Se detectó una relación circular en la papelera.");

                    root = parent;

                    parentFolderId = parent.folder!.parent_folder_id;
                }

                item.root_trash_id = root.trash_id == item.trash_id
                    ? null
                    : root.trash_id;
            }
        }

        /// <summary>
        /// Consulta que obtiene los elementos principales de la papelera cuyo periodo de retención ha vencido o cuya eliminación definitiva se encuentra pendiente.
        /// </summary>
        /// <param name="cancellationToken">Token de cancelación</param>
        /// <returns>Identificadores de los elementos de papelera</returns>
        public async Task<List<int>> GetPurgeCandidates(CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;

            return await _context.Set<Trash>()
                .AsNoTracking()
                .Where(x => x.root_trash_id == null && ((x.status == "TRASHED" && x.expires_at <= now) || x.status == "PURGE_FAILED" || x.status == "PURGING"))
                .OrderBy(x => x.status == "TRASHED" ? 1 : 0)
                .ThenBy(x => x.expires_at)
                .ThenBy(x => x.trash_id)
                .Select(x => x.trash_id)
                .ToListAsync(cancellationToken);
        }

        /// <summary>
        /// Método que obtiene una carpeta y todas sus subcarpetas, recorriendo su estructura jerárquica sin importar el nivel de profundidad.
        /// </summary>
        /// <param name="folderId">Type: int - Identificador de la carpeta principal</param>
        /// <param name="cancellationToken">Type: CancellationToken - Token de cancelación de la operación</param>
        /// <returns>Type: List Folder - Lista de carpetas que conforman la estructura jerárquica</returns>
        private async Task<List<Folder>> GetFolderTree(int folderId, CancellationToken cancellationToken)
        {
            var folder = await _context.Set<Folder>()
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.folder_id == folderId, cancellationToken);

            if (folder is null)
                throw new KeyNotFoundException("La carpeta no existe.");

            if (!folder.parent_folder_id.HasValue)
                throw new ArgumentException("No está permitido eliminar la carpeta raíz de Biblioteca.");

            var folders = new List<Folder> { folder };

            var visited = new HashSet<int> { folderId };

            var pendingIds = new List<int> { folderId };

            while (pendingIds.Any())
            {
                var children = await _context.Set<Folder>()
                    .AsNoTracking()
                    .Where(x => x.parent_folder_id.HasValue && pendingIds.Contains(x.parent_folder_id.Value))
                    .ToListAsync(cancellationToken);

                foreach (var child in children)
                {
                    if (!visited.Add(child.folder_id))
                        throw new InvalidOperationException("Se detectó una relación circular entre carpetas.");

                    folders.Add(child);
                }

                pendingIds = children.Select(x => x.folder_id).ToList();
            }

            return folders;
        }

        /// <summary>
        /// Método que prepara la eliminación definitiva de un elemento de la papelera, identificando sus elementos asociados, validando su disponibilidad y registrando el inicio de la operación.
        /// </summary>
        /// <param name="trashId">Type: int - Identificador del registro de papelera</param>
        /// <param name="documentVersionId">Type: int? - Identificador opcional de la versión del documento</param>
        /// <param name="userId">Type: int? - Identificador del usuario que inicia la eliminación</param>
        /// <param name="userLogin">Type: string - Nombre de usuario utilizado para registrar la auditoría</param>
        /// <param name="automatic">Type: bool - Indica si la eliminación se ejecuta automáticamente</param>
        /// <param name="cancellationToken">Type: CancellationToken - Token de cancelación de la operación</param>
        /// <returns>Type: TrashPurgeBatch - Conjunto de elementos y registros preparados para su eliminación definitiva</returns>
        public async Task<TrashPurgeBatch> PreparePurge(int trashId, int? documentVersionId, int? userId, string userLogin, bool automatic, CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.Database
                .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

            var now = DateTime.UtcNow;

            var trashSet = _context.Set<Trash>();

            var selectedTrash = await trashSet
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.trash_id == trashId, cancellationToken);

            if (selectedTrash is null)
                throw new KeyNotFoundException("El elemento no existe en la papelera.");

            var retry = selectedTrash.status is "PURGING" or "PURGE_FAILED";

            if (selectedTrash.status != "TRASHED" && !retry)
                throw new InvalidOperationException("El elemento no está disponible para eliminación.");

            if (retry && selectedTrash.root_trash_id.HasValue)
                throw new InvalidOperationException("El elemento pertenece a otra eliminación definitiva pendiente.");

            if (automatic && selectedTrash.root_trash_id.HasValue)
                throw new InvalidOperationException("La eliminación automática debe realizarse sobre el registro principal.");

            if (automatic && !retry && selectedTrash.expires_at > now)
                throw new InvalidOperationException("El periodo de retención todavía no ha vencido.");

            if (documentVersionId.HasValue)
            {
                if (retry || !selectedTrash.document_id.HasValue)
                    throw new ArgumentException("El registro seleccionado no corresponde a un documento disponible.");

                var version = await _context.Set<DocumentVersion>()
                    .AsNoTracking()
                    .Include(x => x.document)
                    .FirstOrDefaultAsync(x => x.document_version_id == documentVersionId.Value && x.document_id == selectedTrash.document_id.Value, cancellationToken);

                if (version is null)
                    throw new KeyNotFoundException("La versión no pertenece al documento seleccionado.");

                if (version.deleted_at == null || version.document.deleted_at == null || version.deleted_at != version.document.deleted_at)
                {
                    throw new InvalidOperationException("La versión no pertenece a la eliminación del documento.");
                }

                var exists = await trashSet.AnyAsync(x => x.document_version_id == version.document_version_id, cancellationToken);

                if (exists)
                    throw new InvalidOperationException("La versión ya tiene un registro independiente en la papelera.");

                var versionTrash = new Trash
                {
                    root_trash_id = null,
                    document_version_id = version.document_version_id,
                    expires_at = selectedTrash.expires_at,
                    status = "TRASHED"
                };

                await trashSet.AddAsync(versionTrash, cancellationToken);

                await _context.SaveChangesAsync(cancellationToken);

                _context.Entry(versionTrash).State = EntityState.Detached;

                selectedTrash = versionTrash;
            }

            var batch = new TrashPurgeBatch
            {
                TrashId = selectedTrash.trash_id
            };

            if (selectedTrash.folder_id.HasValue)
            {
                batch.Folders = await GetFolderTree(selectedTrash.folder_id.Value, cancellationToken);

                var folderIds = batch.Folders.Select(x => x.folder_id).ToList();

                batch.Documents = await _context.Set<Document>()
                    .AsNoTracking()
                    .Where(x => folderIds.Contains(x.folder_id))
                    .ToListAsync(cancellationToken);
            }

            else if (selectedTrash.document_id.HasValue)
            {
                var document = await _context.Set<Document>()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.document_id == selectedTrash.document_id.Value, cancellationToken);

                if (document is null)
                    throw new KeyNotFoundException("El documento no existe.");

                batch.Documents.Add(document);
            }

            else if (selectedTrash.document_version_id.HasValue)
            {
                var version = await _context.Set<DocumentVersion>()
                    .AsNoTracking()
                    .Include(x => x.document)
                    .FirstOrDefaultAsync(x => x.document_version_id == selectedTrash.document_version_id.Value, cancellationToken);

                if (version is null)
                    throw new KeyNotFoundException("La versión no existe.");

                batch.Versions.Add(version);

                var hasOtherVersions = await _context.Set<DocumentVersion>()
                    .AnyAsync(x => x.document_id == version.document_id && x.document_version_id != version.document_version_id, cancellationToken);

                if (!hasOtherVersions)
                {
                    if (version.document.deleted_at == null)
                        throw new InvalidOperationException("No se puede eliminar la última versión de un documento activo.");

                    batch.Documents.Add(version.document);
                }
                else if (version.document.deleted_at == null)
                {
                    var hasActiveVersions = await _context.Set<DocumentVersion>()
                        .AnyAsync(x => x.document_id == version.document_id && x.deleted_at == null, cancellationToken);

                    if (!hasActiveVersions)
                        throw new InvalidOperationException("El documento activo no tiene versiones disponibles.");
                }
            }
            else
            {
                throw new InvalidOperationException("El registro de papelera no contiene un elemento válido.");
            }

            var documentIds = batch.Documents.Select(x => x.document_id).Distinct().ToList();

            if (documentIds.Any())
            {
                var versions = await _context.Set<DocumentVersion>()
                    .AsNoTracking()
                    .Where(x => documentIds.Contains(x.document_id))
                    .ToListAsync(cancellationToken);

                batch.Versions.AddRange(versions);
            }

            batch.Versions = batch.Versions.DistinctBy(x => x.document_version_id).ToList();

            if (batch.Folders.Any(x => x.deleted_at == null) || batch.Documents.Any(x => x.deleted_at == null) || batch.Versions.Any(x => x.deleted_at == null))
            {
                throw new InvalidOperationException("La operación contiene elementos activos que no pueden eliminarse.");
            }

            var affectedFolderIds = batch.Folders.Select(x => x.folder_id).ToList();

            var affectedVersionIds = batch.Versions.Select(x => x.document_version_id).ToList();

            var affectedTrash = await trashSet
                .AsNoTracking()
                .Where(x => x.trash_id == batch.TrashId ||
                    (x.folder_id.HasValue && affectedFolderIds.Contains(x.folder_id.Value)) ||
                    (x.document_id.HasValue && documentIds.Contains(x.document_id.Value)) ||
                    (x.document_version_id.HasValue && affectedVersionIds.Contains(x.document_version_id.Value)))
                .ToListAsync(cancellationToken);

            if (batch.Folders.Any(f => !affectedTrash.Any(t => t.folder_id == f.folder_id)) || batch.Documents.Any(d => !affectedTrash.Any(t => t.document_id == d.document_id)))
            {
                throw new InvalidOperationException("Uno o varios elementos no tienen un registro válido en la papelera.");
            }

            foreach (var item in affectedTrash)
            {
                if (retry)
                {
                    var belongsToOperation = item.trash_id == batch.TrashId || item.root_trash_id == batch.TrashId;

                    if (!belongsToOperation || item.status is not ("PURGING" or "PURGE_FAILED"))
                    {
                        throw new InvalidOperationException("Los elementos no corresponden a la eliminación pendiente.");
                    }
                }
                else
                {
                    if (item.status != "TRASHED")
                        throw new InvalidOperationException("Uno o varios elementos tienen otra eliminación pendiente.");

                    if (automatic && item.expires_at > now)
                        throw new InvalidOperationException("Uno o varios elementos todavía están dentro de su periodo de retención.");
                }
            }

            batch.TrashIds = affectedTrash.Select(x => x.trash_id).ToList();

            var affectedDocumentIds = documentIds
                .Concat(batch.Versions.Select(x => x.document_id))
                .Distinct()
                .ToList();

            if (affectedDocumentIds.Any())
            {
                var hasPendingDocumentPurge = await trashSet.AnyAsync(x =>
                    !batch.TrashIds.Contains(x.trash_id) &&
                    (x.status == "PURGING" || x.status == "PURGE_FAILED") &&
                    (
                        (x.document_id.HasValue && affectedDocumentIds.Contains(x.document_id.Value)) ||
                        (x.documentVersion != null && affectedDocumentIds.Contains(x.documentVersion.document_id))
                    ),
                    cancellationToken);

                if (hasPendingDocumentPurge)
                    throw new InvalidOperationException("El documento tiene otra eliminación definitiva pendiente.");
            }

            var hasExternalChildren = await trashSet.AnyAsync(x => x.root_trash_id.HasValue && batch.TrashIds.Contains(x.root_trash_id.Value) && !batch.TrashIds.Contains(x.trash_id), cancellationToken);

            if (hasExternalChildren)
                throw new InvalidOperationException("Existen elementos secundarios que no están incluidos en la operación.");

            await trashSet
                .Where(x => x.trash_id == batch.TrashId)
                .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.root_trash_id, (int?)null), cancellationToken);

            await trashSet
                .Where(x => batch.TrashIds.Contains(x.trash_id) && x.trash_id != batch.TrashId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.root_trash_id, (int?)batch.TrashId), cancellationToken);

            var affectedQuery = trashSet
                .Where(x => batch.TrashIds.Contains(x.trash_id));

            if (!retry)
            {
                await affectedQuery.ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.status, "PURGING")
                    .SetProperty(x => x.purge_started_by, userId)
                    .SetProperty(x => x.purge_started_at, now)
                    .SetProperty(x => x.last_error, (string?)null),
                    cancellationToken);
            }
            else
            {
                await affectedQuery.ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.status, "PURGING")
                    .SetProperty(x => x.last_error, (string?)null),
                    cancellationToken);
            }

            var mode = automatic ? "Automática" : "Manual";

            await _context.Set<Log>().AddAsync(
                CreatePurgeLog(
                    retry ? "Reintentar eliminación" : "Iniciar eliminación definitiva",
                    $"{mode}. Papelera ID: {batch.TrashId}. " +
                    $"Carpetas: {batch.Folders.Count}, " +
                    $"documentos: {batch.Documents.Count}, " +
                    $"versiones: {batch.Versions.Count}.",
                    userLogin),
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return batch;
        }

        /// <summary>
        /// Método que completa la eliminación definitiva de los elementos de la papelera, eliminando sus registros de la base de datos después de la eliminación de los archivos físicos y registrando la auditoría correspondiente.
        /// </summary>
        /// <param name="batch">Type: TrashPurgeBatch - Conjunto de elementos preparados para su eliminación definitiva</param>
        /// <param name="userLogin">Type: string - Nombre de usuario utilizado para registrar la auditoría</param>
        /// <param name="automatic">Type: bool - Indica si la eliminación se ejecuta automáticamente</param>
        /// <param name="cancellationToken">Type: CancellationToken - Token de cancelación de la operación</param>
        public async Task CompletePurge(TrashPurgeBatch batch, string userLogin, bool automatic, CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.Database
                .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

            var trashSet = _context.Set<Trash>();

            var totalPending = await trashSet.CountAsync(x =>
                batch.TrashIds.Contains(x.trash_id) &&
                x.status == "PURGING" &&
                (
                    x.trash_id == batch.TrashId ||
                    x.root_trash_id == batch.TrashId
                ),
                cancellationToken);

            if (totalPending != batch.TrashIds.Count)
                throw new InvalidOperationException("Los registros de papelera han cambiado durante la eliminación.");

            var deletedChildren = await trashSet
                .Where(x => batch.TrashIds.Contains(x.trash_id) && x.root_trash_id == batch.TrashId)
                .ExecuteDeleteAsync(cancellationToken);

            var deletedRoot = await trashSet
                .Where(x => x.trash_id == batch.TrashId && x.root_trash_id == null && x.status == "PURGING")
                .ExecuteDeleteAsync(cancellationToken);

            if (deletedChildren + deletedRoot != batch.TrashIds.Count)
                throw new InvalidOperationException("No se pudieron eliminar todos los registros de papelera.");

            var versionIds = batch.Versions.Select(x => x.document_version_id).ToList();

            if (versionIds.Any())
            {
                var deletedVersions = await _context.Set<DocumentVersion>()
                    .Where(x => versionIds.Contains(x.document_version_id) && x.deleted_at != null)
                    .ExecuteDeleteAsync(cancellationToken);

                if (deletedVersions != versionIds.Count)
                    throw new InvalidOperationException("No se pudieron eliminar todas las versiones.");
            }

            var documentIds = batch.Documents.Select(x => x.document_id).ToList();

            if (documentIds.Any())
            {
                var deletedDocuments = await _context.Set<Document>()
                    .Where(x => documentIds.Contains(x.document_id) && x.deleted_at != null)
                    .ExecuteDeleteAsync(cancellationToken);

                if (deletedDocuments != documentIds.Count)
                    throw new InvalidOperationException("No se pudieron eliminar todos los documentos.");
            }

            var folderIds = batch.Folders.Select(x => x.folder_id).ToList();

            if (folderIds.Any())
            {
                var foldersWithPermissions = await _context.Set<Folder>()
                    .AsTracking()
                    .Include(x => x.folderPermissions)
                        .ThenInclude(x => x.folderRolePermissions)
                    .Where(x => folderIds.Contains(x.folder_id))
                    .ToListAsync(cancellationToken);

                var folderPermissions = foldersWithPermissions
                    .SelectMany(x => x.folderPermissions)
                    .ToList();

                var folderRolePermissions = folderPermissions
                    .SelectMany(x => x.folderRolePermissions)
                    .ToList();

                if (folderRolePermissions.Any())
                {
                    _context.Set<FolderRolePermission>().RemoveRange(folderRolePermissions);

                    await _context.SaveChangesAsync(cancellationToken);
                }

                if (folderPermissions.Any())
                {
                    _context.Set<FolderPermission>().RemoveRange(folderPermissions);

                    await _context.SaveChangesAsync(cancellationToken);
                }

                foreach (var folder in batch.Folders.AsEnumerable().Reverse())
                {
                    var deletedFolder = await _context.Set<Folder>()
                        .Where(x => x.folder_id == folder.folder_id && x.deleted_at != null)
                        .ExecuteDeleteAsync(cancellationToken);

                    if (deletedFolder != 1)
                        throw new InvalidOperationException($"No se pudo eliminar la carpeta {folder.folder_id}.");
                }
            }

            var mode = automatic ? "Automática" : "Manual";

            foreach (var version in batch.Versions)
            {
                await _context.Set<Log>().AddAsync(
                    CreatePurgeLog(
                        "Eliminar versión definitivamente",
                        $"{mode}. Papelera ID: {batch.TrashId}. " +
                        $"Documento: '{version.document_name}' " +
                        $"(ID: {version.document_id}), " +
                        $"versión: {version.version_number} " +
                        $"(ID: {version.document_version_id}). " +
                        "Archivo eliminado del almacenamiento.",
                        userLogin),
                    cancellationToken);
            }

            foreach (var document in batch.Documents)
            {
                await _context.Set<Log>().AddAsync(
                    CreatePurgeLog(
                        "Eliminar documento definitivamente",
                        $"{mode}. Papelera ID: {batch.TrashId}. " +
                        $"Documento '{document.document_name}' " +
                        $"(ID: {document.document_id}).",
                        userLogin),
                    cancellationToken);
            }

            foreach (var folder in batch.Folders)
            {
                await _context.Set<Log>().AddAsync(
                    CreatePurgeLog(
                        "Eliminar carpeta definitivamente",
                        $"{mode}. Papelera ID: {batch.TrashId}. " +
                        $"Carpeta '{folder.folder_name}' " +
                        $"(ID: {folder.folder_id}).",
                        userLogin),
                    cancellationToken);
            }

            await _context.Set<Log>().AddAsync(
                CreatePurgeLog(
                    "Finalizar eliminación definitiva",
                    $"{mode}. Papelera ID: {batch.TrashId}. " +
                    $"Carpetas eliminadas: {batch.Folders.Count}, " +
                    $"documentos eliminados: {batch.Documents.Count}, " +
                    $"versiones eliminadas: {batch.Versions.Count}, " +
                    $"registros de papelera eliminados: {batch.TrashIds.Count}.",
                    userLogin),
                cancellationToken);

            await _context.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        /// <summary>
        /// Método que registra los errores ocurridos durante una eliminación definitiva, actualizando el estado de los elementos afectados y conservando la información necesaria para reintentar la operación.
        /// </summary>
        /// <param name="batch">Type: TrashPurgeBatch - Conjunto de elementos asociados a la eliminación fallida</param>
        /// <param name="userLogin">Type: string - Nombre de usuario utilizado para registrar la auditoría</param>
        /// <param name="error">Type: string - Descripción del error ocurrido durante la eliminación</param>
        /// <param name="cancellationToken">Type: CancellationToken - Token de cancelación de la operación</param>
        public async Task FailPurge(TrashPurgeBatch batch, string userLogin, string error, CancellationToken cancellationToken = default)
        {
            _context.ChangeTracker.Clear();

            await using var transaction = await _context.Database
                .BeginTransactionAsync(cancellationToken);

            var errorMessage = error.Length > 500 ? error[..500] : error;

            var affected = await _context.Set<Trash>()
                .Where(x => batch.TrashIds.Contains(x.trash_id) && x.status == "PURGING")
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.status, "PURGE_FAILED")
                    .SetProperty(x => x.last_error, errorMessage),
                    cancellationToken);

            if (affected > 0)
            {
                await _context.Set<Log>().AddAsync(
                    CreatePurgeLog(
                        "Error eliminación definitiva",
                        $"Papelera ID: {batch.TrashId}. {errorMessage}",
                        userLogin),
                    cancellationToken);

                await _context.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        /// <summary>
        /// Método que construye un registro de auditoría con la información de una operación de eliminación definitiva realizada en la papelera.
        /// </summary>
        /// <param name="action">Type: string - Nombre de la acción realizada</param>
        /// <param name="description">Type: string - Descripción detallada de la operación ejecutada</param>
        /// <param name="userLogin">Type: string - Nombre del usuario responsable de la operación</param>
        /// <returns>Type: Log - Entidad de auditoría con la información de la operación realizada</returns>
        private static Log CreatePurgeLog(string action, string description, string userLogin)
        {
            return new Log
            {
                action = action,
                module = "Papelera",
                description = description.Length > 500 ? description[..500] : description,
                user_name = userLogin,
                created_at = DateTime.UtcNow
            };
        }
    }
}