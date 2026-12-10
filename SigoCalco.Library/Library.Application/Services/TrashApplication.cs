using Library.Application.Interfaces;
using Library.Domain.Interfaces;
using Library.Domain.Models;
using Library.Domain.Dtos;
using AutoMapper;

namespace Library.Application.Services
{
    public class TrashApplication : ITrashApplication
    {
        private readonly ITrashRepository _trashRepository;
        private readonly IStorageService _storageService;
        private readonly IMapper _mapper;

        private static readonly SemaphoreSlim _trashOperationLock = new(1, 1);

        public TrashApplication(ITrashRepository trashRepository,
            IStorageService storageService,
            IMapper mapper)
        {
            _trashRepository = trashRepository;
            _storageService = storageService;
            _mapper = mapper;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para consultar de manera paginada todos los elementos de la papelera, incluyendo su estructura jerárquica y versiones asociadas.
        /// </summary>
        /// <param name="page">Type: int - Número de página</param>
        /// <param name="take">Type: int - Cantidad de registros por página</param>
        /// <returns>Type: PaginatedResultDto TrashItemDto - Elementos de la papelera</returns>
        public async Task<PaginatedResultDto<TrashItemDto>> GetAll(int page, int take)
        {
            if (page <= 0)
                throw new ArgumentException("El número de página debe ser mayor que cero.");

            if (take <= 0)
                throw new ArgumentException("La cantidad de registros debe ser mayor que cero.");

            var (items, children, versions, total) = await _trashRepository.GetAll(page, take);

            var responseItems = new List<TrashItemDto>();

            var childrenByRoot = children
                .Where(x => x.root_trash_id.HasValue)
                .ToLookup(x => x.root_trash_id!.Value);

            var versionsByDocument = versions.ToLookup(x => x.document_id);

            foreach (var item in items)
            {
                var responseItem = MapTrashItem(item, versionsByDocument);

                if (item.folder_id.HasValue)
                {
                    var childItems = childrenByRoot[item.trash_id]
                        .Select(x => MapTrashItem(x, versionsByDocument))
                        .OrderBy(x => x.type == "FOLDER" ? 0 : 1)
                        .ThenBy(x => x.name, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    var foldersById = childItems
                        .Append(responseItem)
                        .Where(x => x.type == "FOLDER" && x.folder_id.HasValue)
                        .ToDictionary(x => x.folder_id!.Value);

                    foreach (var child in childItems)
                    {
                        var parentFolderId = child.type == "FOLDER" ? child.parent_folder_id : child.folder_id;

                        if (parentFolderId.HasValue && foldersById.TryGetValue(parentFolderId.Value, out var parentFolder))
                        {
                            parentFolder.children.Add(child);
                        }
                        else
                        {
                            responseItem.children.Add(child);
                        }
                    }
                }

                responseItems.Add(responseItem);
            }

            return new PaginatedResultDto<TrashItemDto>
            {
                items = responseItems,
                total = total,
                page = page,
                take = take,
                pages = (int)Math.Ceiling((double)total / take)
            };
        }

        /// <summary>
        /// Método que transforma un registro de papelera en su DTO correspondiente, incluyendo las versiones asociadas cuando el elemento representa un documento.
        /// </summary>
        /// <param name="trash">Type: Trash - Elemento de la papelera</param>
        /// <param name="versionsByDocument">Versiones agrupadas por documento</param>
        /// <returns>Type: TrashItemDto - Información del elemento</returns>
        private TrashItemDto MapTrashItem(Trash trash, ILookup<int, DocumentVersion> versionsByDocument)
        {
            TrashItemDto response;

            if (trash.folder is not null)
            {
                response = _mapper.Map<TrashItemDto>(trash.folder);
            }
            else if (trash.document is not null)
            {
                response = _mapper.Map<TrashItemDto>(trash.document);

                foreach (var documentVersion in versionsByDocument[trash.document.document_id])
                {
                    var version = _mapper.Map<TrashItemDto>(documentVersion);

                    version.trash_id = null;
                    version.root_trash_id = trash.root_trash_id ?? trash.trash_id;
                    version.expires_at = trash.expires_at;
                    version.status = trash.status;

                    response.children.Add(version);
                }
            }
            else if (trash.documentVersion is not null)
            {
                response = _mapper.Map<TrashItemDto>(trash.documentVersion);
            }
            else
            {
                throw new InvalidOperationException($"El registro de papelera {trash.trash_id} no contiene un elemento válido.");
            }

            response.trash_id = trash.trash_id;
            response.root_trash_id = trash.root_trash_id;
            response.expires_at = trash.expires_at;
            response.status = trash.status;

            return response;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para restaurar un elemento de la papelera y sus elementos asociados.
        /// </summary>
        /// <param name="trashId">Type: int - Identificador del registro en papelera</param>
        /// <param name="documentVersionId">Type: int? - Identificador opcional de la versión</param>
        /// <param name="userLogin">Type: string - Usuario que realiza la restauración</param>
        public async Task Restore(int trashId, int? documentVersionId, string userLogin)
        {
            if (trashId <= 0)
                throw new ArgumentException("El identificador de la papelera no es válido.");

            if (documentVersionId.HasValue && documentVersionId.Value <= 0)
                throw new ArgumentException("El identificador de la versión no es válido.");

            var log = new Log
            {
                action = "Restaurar",
                module = "Papelera",
                description = $"Se restauró el elemento de papelera (ID: {trashId}).",
                user_name = userLogin,
                created_at = DateTime.UtcNow
            };

            await _trashOperationLock.WaitAsync();

            try
            {
                await _trashRepository.Restore(trashId, documentVersionId, log);
            }
            finally
            {
                _trashOperationLock.Release();
            }
        }

        /// <summary>
        /// Método que consulta los elementos pendientes de eliminación definitiva.
        /// </summary>
        /// <param name="cancellationToken">Token de cancelación</param>
        /// <returns>Identificadores de los elementos pendientes</returns>
        public async Task<List<int>> GetPurgeCandidates(CancellationToken cancellationToken = default)
        {
            return await _trashRepository.GetPurgeCandidates(cancellationToken);
        }

        /// <summary>
        /// Método que permite eliminar definitivamente un elemento de la papelera, sus descendientes y archivos físicos.
        /// </summary>
        /// <param name="trashId">Identificador del registro de papelera</param>
        /// <param name="documentVersionId">Identificador opcional de la versión</param>
        /// <param name="userId">Identificador del usuario</param>
        /// <param name="userLogin">Usuario que ejecuta la operación</param>
        /// <param name="automatic">Indica si la eliminación es automática</param>
        /// <param name="cancellationToken">Token de cancelación</param>
        /// <returns>Información de los elementos eliminados</returns>
        public async Task<TrashPurgeResultDto> Purge(int trashId, int? documentVersionId, int? userId, string userLogin, bool automatic, CancellationToken cancellationToken = default)
        {
            if (trashId <= 0)
                throw new ArgumentException("El identificador de la papelera no es válido.");

            if (documentVersionId.HasValue && documentVersionId.Value <= 0)
            {
                throw new ArgumentException("El identificador de la versión no es válido.");
            }

            if (string.IsNullOrWhiteSpace(userLogin) || userLogin.Length > 100)
            {
                throw new ArgumentException("El usuario de la operación no es válido.");
            }

            await _trashOperationLock.WaitAsync(cancellationToken);

            TrashPurgeBatch? batch = null;

            var deletedFiles = 0;

            int? currentVersionId = null;

            try
            {
                batch = await _trashRepository.PreparePurge(trashId, documentVersionId, userId, userLogin, automatic, cancellationToken);

                foreach (var version in batch.Versions)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    currentVersionId = version.document_version_id;

                    await _storageService.Delete(version.object_key, cancellationToken);

                    deletedFiles++;
                }

                currentVersionId = null;

                await _trashRepository.CompletePurge(batch, userLogin, automatic, cancellationToken);

                return new TrashPurgeResultDto
                {
                    trash_id = trashId,
                    document_version_id = documentVersionId,
                    deleted_folders = batch.Folders.Count,
                    deleted_documents = batch.Documents.Count,
                    deleted_versions = batch.Versions.Count,
                    deleted_files = deletedFiles,
                    deleted_trash_records = batch.TrashIds.Count
                };
            }
            catch (Exception ex)
            {
                if (batch is not null)
                {
                    var error = $"Archivos procesados: {deletedFiles}. " + $"Versión en proceso: {currentVersionId?.ToString() ?? "N/A"}. " + ex.Message;

                    try
                    {
                        await _trashRepository.FailPurge(batch, userLogin, error, CancellationToken.None);
                    }
                    catch (Exception auditException)
                    {
                        throw new AggregateException("Falló la eliminación y el registro de su error.", ex, auditException);
                    }
                }

                throw;
            }
            finally
            {
                _trashOperationLock.Release();
            }
        }
    }
}