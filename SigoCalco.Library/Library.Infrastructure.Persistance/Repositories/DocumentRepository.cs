using Library.Infrastructure.Persistance.Data;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Interfaces;
using Library.Domain.Models;
using MySqlConnector;
using System.Data;

namespace Library.Infrastructure.Persistance.Repositories
{
    public class DocumentRepository : Repository<Document>, IDocumentRepository
    {
        private readonly SigoCalcoContext _context;

        public DocumentRepository(SigoCalcoContext context) : base(context)
        {
            _context = context;
        }

        /// <summary>
        /// Consulta que obtiene la última versión activa de todos los documentos activos pertenecientes a una carpeta determinada.
        /// </summary>
        /// <param name="folderId">Type: int - Id de la carpeta a consultar</param>
        /// <returns>Type: List DocumentVersion - Lista de documentos con su última versión activa</returns>
        public async Task<List<DocumentVersion>> GetByFolderId(int folderId)
        {
            return await _context.Set<DocumentVersion>()
                .AsNoTracking()
                .Include(x => x.document)
                .Where(x => x.document.folder_id == folderId && x.document.deleted_at == null && x.deleted_at == null &&
                            !x.document.documentVersions
                                .Any(v => v.version_number > x.version_number && v.deleted_at == null))
                .OrderBy(x => x.document.document_name)
                .ThenBy(x => x.document_id)
                .ToListAsync();
        }

        /// <summary>
        /// Consulta que obtiene una versión activa específica de un documento activo.
        /// </summary>
        /// <param name="documentVersionId">Type: int - Id de la versión del documento</param>
        /// <returns>Type: DocumentVersion? - Información de la versión solicitada</returns>
        public async Task<DocumentVersion?> GetVersionById(int documentVersionId)
        {
            return await _context.Set<DocumentVersion>()
                .AsNoTracking()
                .Include(x => x.document)
                .FirstOrDefaultAsync(x => x.document_version_id == documentVersionId && x.document.deleted_at == null && x.deleted_at == null);
        }

        /// <summary>
        /// Consulta que obtiene la información de un documento activo, incluyendo todas sus versiones que no se encuentran eliminadas.
        /// </summary>
        /// <param name="documentId">Type: int - Id del documento a consultar</param>
        /// <returns>Type: Document? - Información del documento y sus versiones activas</returns>
        public async Task<Document?> GetDetailById(int documentId)
        {
            return await _context.Set<Document>()
                .AsNoTracking()
                .Include(x => x.documentVersions
                    .Where(v => v.deleted_at == null)
                    .OrderByDescending(v => v.version_number))
                .FirstOrDefaultAsync(x => x.document_id == documentId && x.deleted_at == null);
        }

        /// <summary>
        /// Consulta que verifica la existencia de un documento con un nombre específico dentro de una carpeta determinada.
        /// </summary>
        /// <param name="folderId">Type: int - Id de la carpeta</param>
        /// <param name="documentName">Type: string - Nombre del documento a validar</param>
        /// <returns>Type: bool - Resultado de la validación de existencia del documento</returns>
        public async Task<bool> ExistsByName(int folderId, string documentName)
        {
            return await _context.Set<Document>()
                .AsNoTracking()
                .AnyAsync(x => x.folder_id == folderId && x.document_name == documentName);
        }

        /// <summary>
        /// Método para registrar un nuevo documento, su primera versión y el registro de auditoría asociado.
        /// </summary>
        /// <param name="document">Type: Document - Entidad del documento a almacenar</param>
        /// <param name="log">Type: Log - Entidad de auditoría asociada al registro</param>
        /// <returns>Type: void - Resultado de la ejecución del proceso de almacenamiento</returns>
        public async Task CreateDocument(Document document, Log log)
        {
            await _context.Set<Document>().AddAsync(document);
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
        /// Método que permite registrar una nueva versión de un documento existente y actualizar su información de auditoría.
        /// </summary>
        /// <param name="version">Type: DocumentVersion - Nueva versión del documento</param>
        /// <param name="folderId">Type: int - Identificador de la carpeta autorizada</param>
        /// <param name="log">Type: Log - Entidad de auditoría</param>
        public async Task CreateVersion(DocumentVersion version, int folderId, Log log)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            var document = await GetDocumentForUpdate(version.document_id, folderId);

            var lastVersionNumber = await _context.Set<DocumentVersion>()
                .Where(x => x.document_id == document.document_id)
                .MaxAsync(x => (uint?)x.version_number) ?? 0u;

            version.version_number = checked(lastVersionNumber + 1u);

            document.updated_by = version.created_by;
            document.updated_by_name = version.created_by_name;
            document.updated_at = version.created_at;

            log.description = $"Se cargó la versión {version.version_number} " +
                              $"del documento '{document.document_name}' " +
                              $"(ID: {document.document_id}).";

            await _context.Set<DocumentVersion>().AddAsync(version);
            await _context.Set<Log>().AddAsync(log);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
            {
                throw new DuplicateNameException("Ya existe un registro con los mismos datos de la versión.", ex);
            }

            await transaction.CommitAsync();
        }

        /// <summary>
        /// Método que permite enviar una versión específica de un documento a la papelera de reciclaje.
        /// </summary>
        /// <param name="documentId">Type: int - Identificador del documento</param>
        /// <param name="folderId">Type: int - Identificador de la carpeta autorizada</param>
        /// <param name="documentVersionId">Type: int - Identificador de la versión</param>
        /// <param name="userId">Type: int - Identificador del usuario</param>
        /// <param name="userName">Type: string? - Nombre completo del usuario</param>
        /// <param name="deletedAt">Type: DateTime - Fecha de eliminación lógica</param>
        /// <param name="expiresAt">Type: DateTime - Fecha de vencimiento en papelera</param>
        /// <param name="log">Type: Log - Entidad de auditoría</param>
        /// <returns>Type: int - Identificador del registro en papelera</returns>
        public async Task<int> DeleteVersion(int documentId, int folderId, int documentVersionId, int userId, string? userName, DateTime deletedAt, DateTime expiresAt, Log log)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);

            var document = await GetDocumentForUpdate(documentId, folderId);

            var documentVersion = await _context.Set<DocumentVersion>()
                .AsTracking()
                .FirstOrDefaultAsync(x => x.document_version_id == documentVersionId && x.document_id == documentId && x.deleted_at == null);

            if (documentVersion is null)
                throw new KeyNotFoundException("La versión no existe o ya se encuentra eliminada.");

            var hasOtherVersions = await _context.Set<DocumentVersion>()
                .AnyAsync(x => x.document_id == document.document_id && x.document_version_id != documentVersionId && x.deleted_at == null);

            documentVersion.deleted_by = userId;
            documentVersion.deleted_by_name = userName;
            documentVersion.deleted_at = deletedAt;

            Trash trash;

            if (hasOtherVersions)
            {
                document.updated_by = userId;
                document.updated_by_name = userName;
                document.updated_at = deletedAt;

                trash = new Trash
                {
                    root_trash_id = null,
                    folder_id = null,
                    document_id = null,
                    document_version_id = documentVersionId,
                    expires_at = expiresAt,
                    status = "TRASHED"
                };
            }
            else
            {
                document.deleted_by = userId;
                document.deleted_by_name = userName;
                document.deleted_at = deletedAt;

                trash = new Trash
                {
                    root_trash_id = null,
                    folder_id = null,
                    document_id = documentId,
                    document_version_id = null,
                    expires_at = expiresAt,
                    status = "TRASHED"
                };

                log.action = "Eliminar documento";
                log.description = $"Se envió a la papelera el documento " +
                                  $"'{document.document_name}' " +
                                  $"(ID: {documentId}), debido a la eliminación " +
                                  $"de su última versión activa " +
                                  $"(Versión: {documentVersion.version_number}).";
            }

            await _context.Set<Trash>().AddAsync(trash);
            await _context.Set<Log>().AddAsync(log);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
            {
                throw new DuplicateNameException("El elemento ya se encuentra registrado en la papelera.", ex);
            }

            await transaction.CommitAsync();

            return trash.trash_id;
        }

        /// <summary>
        /// Consulta que obtiene y bloquea temporalmente el documento para realizar operaciones sobre sus versiones.
        /// </summary>
        /// <param name="documentId">Type: int - Identificador del documento</param>
        /// <param name="folderId">Type: int - Identificador de la carpeta autorizada</param>
        /// <returns>Type: Document - Documento activo</returns>
        private async Task<Document> GetDocumentForUpdate(int documentId, int folderId)
        {
            var documents = await _context.Set<Document>()
                .FromSqlInterpolated(
                    $@"SELECT *
                       FROM sigocalco_library_document
                       WHERE document_id = {documentId}
                       FOR UPDATE")
                .AsTracking()
                .ToListAsync();

            var document = documents.SingleOrDefault();

            if (document is null || document.deleted_at != null)
                throw new KeyNotFoundException("El documento no existe o no está disponible.");

            if (document.folder_id != folderId)
                throw new ArgumentException("La ubicación del documento ha cambiado. Consulte nuevamente su información.");

            return document;
        }
    }
}